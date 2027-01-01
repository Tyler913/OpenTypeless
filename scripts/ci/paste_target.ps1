# The window scripts/ci/run_paste_check.py pastes into: a text box, whose text goes to a file as it changes, or only a button,
# which takes no text.
param([string]$Title, [string]$File, [ValidateSet('text', 'button')][string]$Kind = 'text')
Add-Type -AssemblyName System.Windows.Forms
$form = New-Object System.Windows.Forms.Form
$form.Text = $Title
$form.TopMost = $true
if ($Kind -eq 'text') {
    $box = New-Object System.Windows.Forms.TextBox
    $box.Multiline = $true
    $box.Add_TextChanged({ [System.IO.File]::WriteAllText($File, $box.Text, [System.Text.Encoding]::UTF8) })
} else {
    $box = New-Object System.Windows.Forms.Button
}
$box.Dock = 'Fill'
$form.Controls.Add($box)
$form.Add_Shown({ $form.Activate(); $box.Focus() | Out-Null })
[System.Windows.Forms.Application]::Run($form)
