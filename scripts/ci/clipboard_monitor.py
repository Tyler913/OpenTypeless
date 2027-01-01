#!/usr/bin/env python3
"""A clipboard monitor for run_paste_check.py (Windows only): reads the text of every new clipboard entry at once, as
clipboard managers and some chat apps do, without minding the formats that ask monitors not to.

    clipboard_monitor.py window|unnamed|rewrite <file>

window: opens the clipboard with its own window. unnamed: without one. rewrite: without one, and puts the text it read back
as an entry of its own. Each read is a line in the file: a JSON string, or null when it got no text.
"""
import ctypes
from ctypes import wintypes
import json
import sys
import time

CF_UNICODETEXT = 13
GMEM_MOVEABLE = 2
WM_CLIPBOARDUPDATE = 0x031D
HWND_MESSAGE = -3


def main(mode, file):
    user32 = ctypes.WinDLL("user32", use_last_error=True)
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    user32.CreateWindowExW.restype = wintypes.HWND
    user32.CreateWindowExW.argtypes = [wintypes.DWORD, wintypes.LPCWSTR, wintypes.LPCWSTR, wintypes.DWORD] + [ctypes.c_int] * 4 + [
        wintypes.HWND, wintypes.HMENU, wintypes.HINSTANCE, wintypes.LPVOID]
    user32.AddClipboardFormatListener.argtypes = [wintypes.HWND]
    user32.OpenClipboard.argtypes = [wintypes.HWND]
    user32.GetClipboardData.restype = wintypes.HANDLE
    user32.GetClipboardData.argtypes = [wintypes.UINT]
    user32.SetClipboardData.restype = wintypes.HANDLE
    user32.SetClipboardData.argtypes = [wintypes.UINT, wintypes.HANDLE]
    kernel32.GlobalAlloc.restype = wintypes.HGLOBAL
    kernel32.GlobalAlloc.argtypes = [wintypes.UINT, ctypes.c_size_t]
    kernel32.GlobalLock.restype = wintypes.LPVOID
    kernel32.GlobalLock.argtypes = [wintypes.HGLOBAL]
    kernel32.GlobalUnlock.argtypes = [wintypes.HGLOBAL]

    def opened():
        for _ in range(20):
            if user32.OpenClipboard(window if mode == "window" else None):
                return True
            time.sleep(0.005)
        return False

    def read():
        if not opened():
            return None
        try:
            handle = user32.GetClipboardData(CF_UNICODETEXT)
            pointer = kernel32.GlobalLock(handle) if handle else None
            if not pointer:
                return None
            try:
                return ctypes.wstring_at(pointer)
            finally:
                kernel32.GlobalUnlock(handle)
        finally:
            user32.CloseClipboard()

    def write(text):
        if not opened():
            return
        try:
            user32.EmptyClipboard()
            data = text.encode("utf-16-le") + b"\0\0"
            handle = kernel32.GlobalAlloc(GMEM_MOVEABLE, len(data))
            ctypes.memmove(kernel32.GlobalLock(handle), data, len(data))
            kernel32.GlobalUnlock(handle)
            user32.SetClipboardData(CF_UNICODETEXT, handle)
        finally:
            user32.CloseClipboard()

    window = user32.CreateWindowExW(0, "STATIC", "clipboard monitor", 0, 0, 0, 0, 0, HWND_MESSAGE, None, None, None)
    if not window or not user32.AddClipboardFormatListener(window):
        raise ctypes.WinError(ctypes.get_last_error())
    written = None
    message = wintypes.MSG()
    with open(file, "w", encoding="utf-8") as log:
        log.write("")
        log.flush()
        # The listener's message is posted, so it comes out of GetMessage here.
        while user32.GetMessageW(ctypes.byref(message), None, 0, 0) > 0:
            if message.message != WM_CLIPBOARDUPDATE:
                continue
            text = read()
            log.write(json.dumps(text) + "\n")
            log.flush()
            if mode == "rewrite" and text and text != written:
                written = text
                write(text)


if __name__ == "__main__":
    main(*sys.argv[1:])
