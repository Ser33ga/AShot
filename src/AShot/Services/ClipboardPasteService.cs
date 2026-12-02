using System.Collections.Specialized;
using System.IO;
using System.Text;
using System.Windows;
using AShot.Models;
using AShot.Native;

namespace AShot.Services;

public static class ClipboardPasteService
{
    public static bool CopyFileToClipboard(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return false;

        try
        {
            var files = new StringCollection { filePath };
            Clipboard.SetFileDropList(files);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool CopyPathTextToClipboard(string filePath, string? template = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return false;

        try
        {
            var tpl = string.IsNullOrWhiteSpace(template) ? "{path}" : template;
            var text = tpl.Replace("{path}", filePath, StringComparison.OrdinalIgnoreCase)
                          .Replace("{name}", Path.GetFileName(filePath), StringComparison.OrdinalIgnoreCase);
            Clipboard.SetText(text);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<bool> PasteFileToActiveChatAsync(string filePath, bool autoSendCtrlV)
    {
        if (!CopyFileToClipboard(filePath))
            return false;

        if (!autoSendCtrlV)
            return true;

        await WaitForModifierReleaseAndPasteAsync();
        return true;
    }

    public static async Task<bool> PastePathToActiveChatAsync(string filePath, string? template, bool autoSendCtrlV)
    {
        if (!CopyPathTextToClipboard(filePath, template))
            return false;

        if (!autoSendCtrlV)
            return true;

        await WaitForModifierReleaseAndPasteAsync();
        return true;
    }

    public static async Task<(bool Ok, bool IncludedKeys)> PasteVideoAndKeysToActiveChatAsync(
        string videoPath,
        string? template,
        VideoAndKeysPasteMode mode,
        bool autoSendCtrlV)
    {
        if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            return (false, false);

        string keysPath = KeystrokeLogService.GetLogPathForVideo(videoPath);
        bool hasKeys = File.Exists(keysPath);

        try
        {
            if (mode == VideoAndKeysPasteMode.FilesDrop)
            {
                var files = new StringCollection { videoPath };
                if (hasKeys) files.Add(keysPath);
                Clipboard.SetFileDropList(files);
            }
            else
            {
                var tpl = string.IsNullOrWhiteSpace(template) ? "{path}" : template;
                var videoLine = tpl.Replace("{path}", videoPath, StringComparison.OrdinalIgnoreCase)
                                   .Replace("{name}", Path.GetFileName(videoPath), StringComparison.OrdinalIgnoreCase);

                var sb = new StringBuilder();
                sb.Append(videoLine);

                if (hasKeys)
                {
                    if (mode == VideoAndKeysPasteMode.PathAndInlineLog)
                    {
                        var logContent = File.ReadAllText(keysPath, Encoding.UTF8).Trim();
                        sb.AppendLine();
                        sb.AppendLine("```text");
                        sb.AppendLine(logContent);
                        sb.Append("```");
                    }
                    else
                    {
                        sb.AppendLine();
                        sb.Append(keysPath);
                    }
                }

                Clipboard.SetText(sb.ToString());
            }
        }
        catch
        {
            return (false, hasKeys);
        }

        if (autoSendCtrlV)
            await WaitForModifierReleaseAndPasteAsync();

        return (true, hasKeys);
    }

    private static async Task WaitForModifierReleaseAndPasteAsync()
    {
        // Wait briefly for user to release Alt/Shift/Win from the global hotkey
        for (int i = 0; i < 16; i++)
        {
            bool anyMod = Win32.IsKeyDown(Win32.VK_MENU) ||
                          Win32.IsKeyDown(Win32.VK_SHIFT) ||
                          Win32.IsKeyDown(Win32.VK_LWIN) ||
                          Win32.IsKeyDown(Win32.VK_RWIN);
            if (!anyMod) break;
            await Task.Delay(25);
        }

        await Task.Delay(35);
        Win32.SendCtrlV();
    }
}
