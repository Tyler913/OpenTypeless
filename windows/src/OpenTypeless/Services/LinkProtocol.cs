using System.IO.Pipes;
using System.Text;
using Microsoft.Win32;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// opentypeless:// links (see <see cref="AppLink"/>): the per-user registration that has Windows open them with this app,
/// and the pipe a second launch hands its link over to the copy already running.
/// </summary>
public static class LinkProtocol
{
    private const string ClassKey = @"Software\Classes\" + AppLink.Scheme;

    /// <summary>The pipe's name: one per signed-in session, and (with <see cref="PipeOptions.CurrentUserOnly"/>) per user.</summary>
    private static readonly string PipeName = $"OpenTypeless.Links.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    /// <summary>The link in a launch's arguments, as Windows passes it ("%1"), if any.</summary>
    public static string? LinkIn(IEnumerable<string> args) =>
        args.FirstOrDefault(a => a.StartsWith(AppLink.Scheme + ":", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Points the opentypeless scheme at this copy, under the current user's classes, unless it already does. Not for a
    /// development build (run from bin\), which would take links away from the installed app.
    /// </summary>
    public static void Register()
    {
        if (LaunchAtLogin.IsDevelopmentBuild || Environment.ProcessPath is not { } exe) return;
        var command = $"\"{exe}\" \"%1\"";
        try
        {
            using (var open = Registry.CurrentUser.OpenSubKey(ClassKey + @"\shell\open\command"))
            {
                if (open?.GetValue("") as string == command) return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(ClassKey);
            key.SetValue("", "URL:OpenTypeless", RegistryValueKind.String);
            key.SetValue("URL Protocol", "", RegistryValueKind.String);
            using (var icon = key.CreateSubKey("DefaultIcon")) icon.SetValue("", $"\"{exe}\",0", RegistryValueKind.String);
            using (var shell = key.CreateSubKey(@"shell\open\command")) shell.SetValue("", command, RegistryValueKind.String);
            AppLog.Debug("links", "opentypeless:// registered");
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            AppLog.Debug("links", "couldn't register opentypeless://: " + error.Message);
        }
    }

    /// <summary>Hands <paramref name="link"/> to the copy already running. False when it couldn't be reached.</summary>
    public static bool Forward(string link)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(link.Length > AppLink.MaxLength ? link[..AppLink.MaxLength] : link);
            pipe.Write(bytes);
            pipe.Flush();
            return true;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Listens for links from later launches, calling <paramref name="received"/> (on a background thread) with each.</summary>
    public static void Listen(Action<string> received)
    {
        new Thread(() =>
        {
            var buffer = new byte[AppLink.MaxLength * 4];
            while (true)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                                                               PipeOptions.CurrentUserOnly);
                    pipe.WaitForConnection();
                    var length = 0;
                    int read;
                    while (length < buffer.Length && (read = pipe.Read(buffer, length, buffer.Length - length)) > 0) length += read;
                    if (length > 0) received(Encoding.UTF8.GetString(buffer, 0, length));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    AppLog.Debug("links", "link pipe: " + error.Message);
                    Thread.Sleep(1000);
                }
            }
        }) { IsBackground = true, Name = "OpenTypeless links" }.Start();
    }
}
