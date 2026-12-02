using System.Windows.Input;

namespace AShot.Models;

public enum HotkeyAction
{
    OpenApp,
    RecordWithPicker,
    RecordLastSettings,
    ToggleLiveDraw,
    StopRecording,
    EditLastClip,
    PasteFileToChat,
    PastePathToChat,
    PasteVideoAndKeysToChat,
    OpenRecentClips
}

public class HotkeyBinding
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }
    public bool Enabled { get; set; } = true;

    public HotkeyBinding() { }

    public HotkeyBinding(uint modifiers, uint virtualKey, bool enabled = true)
    {
        Modifiers = modifiers;
        VirtualKey = virtualKey;
        Enabled = enabled;
    }

    public static HotkeyBinding FromWpf(ModifierKeys mods, Key key)
    {
        uint m = 0;
        if (mods.HasFlag(ModifierKeys.Control)) m |= MOD_CONTROL;
        if (mods.HasFlag(ModifierKeys.Alt)) m |= MOD_ALT;
        if (mods.HasFlag(ModifierKeys.Shift)) m |= MOD_SHIFT;
        if (mods.HasFlag(ModifierKeys.Windows)) m |= MOD_WIN;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        return new HotkeyBinding(m, vk, vk != 0);
    }

    public string ToDisplayString()
    {
        if (!Enabled || VirtualKey == 0)
            return "Не задан";

        var parts = new List<string>();
        if ((Modifiers & MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((Modifiers & MOD_ALT) != 0) parts.Add("Alt");
        if ((Modifiers & MOD_SHIFT) != 0) parts.Add("Shift");
        if ((Modifiers & MOD_WIN) != 0) parts.Add("Win");

        var key = KeyInterop.KeyFromVirtualKey((int)VirtualKey);
        parts.Add(FormatKeyName(key));
        return string.Join(" + ", parts);
    }

    private static string FormatKeyName(Key key) => key switch
    {
        Key.D0 => "0",
        Key.D1 => "1",
        Key.D2 => "2",
        Key.D3 => "3",
        Key.D4 => "4",
        Key.D5 => "5",
        Key.D6 => "6",
        Key.D7 => "7",
        Key.D8 => "8",
        Key.D9 => "9",
        Key.Oem3 => "~",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemPipe => "\\",
        Key.OemSemicolon => ";",
        Key.OemQuotes => "'",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        _ => key.ToString()
    };

    public HotkeyBinding Clone() => new(Modifiers, VirtualKey, Enabled);
}

public static class HotkeyActionMeta
{
    public static string GetTitle(HotkeyAction action) => action switch
    {
        HotkeyAction.OpenApp => "Открыть AShot полностью",
        HotkeyAction.RecordWithPicker => "Запись с выбором настроек / окна",
        HotkeyAction.RecordLastSettings => "Мгновенная запись (последние настройки)",
        HotkeyAction.ToggleLiveDraw => "Обвести / рисовать во время записи",
        HotkeyAction.StopRecording => "Закончить запись",
        HotkeyAction.EditLastClip => "Редактировать последнюю запись",
        HotkeyAction.PasteFileToChat => "Вставить файл в любой чат",
        HotkeyAction.PastePathToChat => "Вставить путь / промпт в чат",
        HotkeyAction.PasteVideoAndKeysToChat => "Вставить видео + лог клавиш в чат",
        HotkeyAction.OpenRecentClips => "Открыть недавние записи",
        _ => action.ToString()
    };

    public static string GetDescription(HotkeyAction action) => action switch
    {
        HotkeyAction.OpenApp => "Показать и сфокусировать главное окно с библиотекой и настройками",
        HotkeyAction.RecordWithPicker => "Открыть быстрое меню выбора окна, монитора, области и звука",
        HotkeyAction.RecordLastSettings => "Сразу начать запись по последним параметрам без лишних окон",
        HotkeyAction.ToggleLiveDraw => "Включить/выключить рисование поверх экрана прямо во время записи",
        HotkeyAction.StopRecording => "Завершить текущую запись и сохранить MP4",
        HotkeyAction.EditLastClip => "Открыть последний клип: рисование поверх видео и запись голоса сверху",
        HotkeyAction.PasteFileToChat => "Кладёт MP4 в буфер как файл (CF_HDROP) и жмёт Ctrl+V (Telegram, Discord, браузер)",
        HotkeyAction.PastePathToChat => "Вставляет путь/шаблон на MP4 в активное окно (идеально для AI-чатов)",
        HotkeyAction.PasteVideoAndKeysToChat => "Вставляет последнюю запись вместе с логом клавиш (.keys.txt) в активный чат",
        HotkeyAction.OpenRecentClips => "Мгновенный попап с последними записями, превью и действиями",
        _ => ""
    };
}
