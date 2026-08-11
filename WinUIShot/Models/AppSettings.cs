using System.Text;
using Windows.System;

namespace WinUIShot.Models;

public enum CaptureMode
{
    Rectangle,
    FullScreen,
    Window
}

public enum SaveBehavior
{
    ClipboardOnly,
    AutoSaveToDefaultFolder,
    AskEveryTime
}

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}

public sealed class AppHotkey
{
    public HotkeyModifiers Modifiers { get; set; } =
        HotkeyModifiers.Control | HotkeyModifiers.Shift;

    public int VirtualKeyValue { get; set; } = (int)VirtualKey.S;

    public AppHotkey Clone()
    {
        return new AppHotkey
        {
            Modifiers = Modifiers,
            VirtualKeyValue = VirtualKeyValue
        };
    }

    public uint ToNativeModifiers(bool includeNoRepeat = true)
    {
        uint value = 0;

        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) value |= 0x0001;
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) value |= 0x0002;
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) value |= 0x0004;
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) value |= 0x0008;
        if (includeNoRepeat) value |= 0x4000;

        return value;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();

        if (Modifiers.HasFlag(HotkeyModifiers.Control)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) sb.Append("Shift+");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) sb.Append("Win+");

        sb.Append(VirtualKeyValueToString(VirtualKeyValue));
        return sb.ToString();
    }

    public static bool TryParse(string? text, out AppHotkey hotkey, out string error)
    {
        hotkey = new AppHotkey();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "热键不能为空。";
            return false;
        }

        var tokens = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            error = "热键格式无效。示例：Ctrl+Shift+S";
            return false;
        }

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        int? vk = null;

        foreach (var token in tokens)
        {
            switch (token.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= HotkeyModifiers.Control;
                    break;
                case "SHIFT":
                    modifiers |= HotkeyModifiers.Shift;
                    break;
                case "ALT":
                    modifiers |= HotkeyModifiers.Alt;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= HotkeyModifiers.Win;
                    break;
                default:
                    vk = ParseVirtualKey(token);
                    if (vk is null)
                    {
                        error = $"不支持的按键：{token}";
                        return false;
                    }
                    break;
            }
        }

        if (vk is null)
        {
            error = "请指定主键，例如 S / F8 / PrintScreen。";
            return false;
        }

        hotkey = new AppHotkey
        {
            Modifiers = modifiers,
            VirtualKeyValue = vk.Value
        };
        return true;
    }

    private static int? ParseVirtualKey(string token)
    {
        var normalized = token.ToUpperInvariant();

        if (normalized.Length == 1 && normalized[0] >= 'A' && normalized[0] <= 'Z')
            return normalized[0];

        if (normalized.Length == 1 && normalized[0] >= '0' && normalized[0] <= '9')
            return normalized[0];

        if (normalized.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(normalized[1..], out int fn) &&
            fn >= 1 &&
            fn <= 24)
        {
            return 0x70 + (fn - 1);
        }

        return normalized switch
        {
            "PRTSC" or "PRINTSCREEN" => 0x2C,
            "SPACE" => 0x20,
            "ESC" or "ESCAPE" => 0x1B,
            "TAB" => 0x09,
            "ENTER" => 0x0D,
            "HOME" => 0x24,
            "END" => 0x23,
            "INSERT" => 0x2D,
            "DELETE" => 0x2E,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            _ => null
        };
    }

    private static string VirtualKeyValueToString(int vk)
    {
        if (vk >= 'A' && vk <= 'Z')
            return ((char)vk).ToString();

        if (vk >= '0' && vk <= '9')
            return ((char)vk).ToString();

        if (vk >= 0x70 && vk <= 0x87)
            return $"F{vk - 0x70 + 1}";

        return vk switch
        {
            0x2C => "PrintScreen",
            0x20 => "Space",
            0x1B => "Esc",
            0x09 => "Tab",
            0x0D => "Enter",
            0x24 => "Home",
            0x23 => "End",
            0x2D => "Insert",
            0x2E => "Delete",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            _ => $"VK_{vk:X2}"
        };
    }
}

public sealed class AppSettings
{
    public const int DefaultAnnotationColorArgb = unchecked((int)0xFFE63737);

    public int JpegQuality { get; set; } = 90;

    public string DefaultSaveFolder { get; set; } =
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    public AppHotkey Hotkey { get; set; } = new();

    public CaptureMode DefaultCaptureMode { get; set; } = CaptureMode.Rectangle;

    public SaveBehavior SaveBehavior { get; set; } = SaveBehavior.AutoSaveToDefaultFolder;

    public bool CopyJpegFileToClipboard { get; set; } = true;

    public int AnnotationColorArgb { get; set; } = DefaultAnnotationColorArgb;

    public int? FloatingWindowX { get; set; }

    public int? FloatingWindowY { get; set; }

    public bool StartMainWindowVisible { get; set; } = true;

    public AppSettings Clone()
    {
        return new AppSettings
        {
            JpegQuality = JpegQuality,
            DefaultSaveFolder = DefaultSaveFolder,
            Hotkey = Hotkey.Clone(),
            DefaultCaptureMode = DefaultCaptureMode,
            SaveBehavior = SaveBehavior,
            CopyJpegFileToClipboard = CopyJpegFileToClipboard,
            AnnotationColorArgb = AnnotationColorArgb,
            FloatingWindowX = FloatingWindowX,
            FloatingWindowY = FloatingWindowY,
            StartMainWindowVisible = StartMainWindowVisible
        };
    }
}
