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

public enum DrawHotkeyAction
{
    ToolPen,
    ToolEllipse,
    ToolArrow,
    ToolRectangle,
    ToolText,
    ToolCursor,
    ColorRed,
    ColorYellow,
    ColorGreen,
    ColorCyan,
    ColorWhite,
    CycleColor,
    BrushThinner,
    BrushThicker,
    Undo,
    ClearAll,
    ExitDrawMode
}

public enum HotkeyPreset
{
    Standard,
    GamerFKeys,
    DevCtrlShift,
    MouseOnly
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

    public bool Matches(uint vk, bool ctrl, bool alt, bool shift, bool win = false)
    {
        if (!Enabled || VirtualKey == 0 || VirtualKey != vk)
            return false;

        uint actual = 0;
        if (ctrl) actual |= MOD_CONTROL;
        if (alt) actual |= MOD_ALT;
        if (shift) actual |= MOD_SHIFT;
        if (win) actual |= MOD_WIN;

        return Modifiers == actual;
    }

    public bool MatchesWpf(Key key, ModifierKeys mods)
    {
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        return Matches(
            vk,
            mods.HasFlag(ModifierKeys.Control),
            mods.HasFlag(ModifierKeys.Alt),
            mods.HasFlag(ModifierKeys.Shift),
            mods.HasFlag(ModifierKeys.Windows));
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
        Key.Escape => "Esc",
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
        HotkeyAction.ToggleLiveDraw => "Обвести / рисовать поверх экрана",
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
        HotkeyAction.ToggleLiveDraw => "Включить/выключить рисование поверх экрана (во время записи или отдельно)",
        HotkeyAction.StopRecording => "Завершить текущую запись и сохранить MP4",
        HotkeyAction.EditLastClip => "Открыть последний клип: рисование поверх видео, озвучка и GIF",
        HotkeyAction.PasteFileToChat => "Кладёт MP4/GIF в буфер как файл (CF_HDROP) и жмёт Ctrl+V (Telegram, Discord, браузер)",
        HotkeyAction.PastePathToChat => "Вставляет путь/шаблон на MP4 в активное окно (идеально для AI-чатов)",
        HotkeyAction.PasteVideoAndKeysToChat => "Вставляет последнюю запись вместе с логом клавиш (.keys.txt) в активный чат",
        HotkeyAction.OpenRecentClips => "Мгновенный попап с последними записями, превью и действиями",
        _ => ""
    };

    public static string GetDrawTitle(DrawHotkeyAction action) => action switch
    {
        DrawHotkeyAction.ToolPen => "Инструмент: Кисть",
        DrawHotkeyAction.ToolEllipse => "Инструмент: Овал / круг",
        DrawHotkeyAction.ToolArrow => "Инструмент: Стрелка",
        DrawHotkeyAction.ToolRectangle => "Инструмент: Рамка",
        DrawHotkeyAction.ToolText => "Инструмент: Текст (в редакторе)",
        DrawHotkeyAction.ToolCursor => "Инструмент: Курсор (в редакторе)",
        DrawHotkeyAction.ColorRed => "Цвет: Красный",
        DrawHotkeyAction.ColorYellow => "Цвет: Жёлтый",
        DrawHotkeyAction.ColorGreen => "Цвет: Зелёный",
        DrawHotkeyAction.ColorCyan => "Цвет: Голубой",
        DrawHotkeyAction.ColorWhite => "Цвет: Белый",
        DrawHotkeyAction.CycleColor => "Следующий цвет по кругу",
        DrawHotkeyAction.BrushThinner => "Уменьшить толщину кисти",
        DrawHotkeyAction.BrushThicker => "Увеличить толщину кисти",
        DrawHotkeyAction.Undo => "Отменить последний штрих",
        DrawHotkeyAction.ClearAll => "Очистить все обводки",
        DrawHotkeyAction.ExitDrawMode => "Выйти из режима рисования",
        _ => action.ToString()
    };

    public static string GetDrawDescription(DrawHotkeyAction action) => action switch
    {
        DrawHotkeyAction.ToolPen => "Свободное рисование от руки",
        DrawHotkeyAction.ToolEllipse => "Нарисовать овал или круг",
        DrawHotkeyAction.ToolArrow => "Нарисовать указательную стрелку",
        DrawHotkeyAction.ToolRectangle => "Выделить область прямоугольной рамкой",
        DrawHotkeyAction.ToolText => "Добавить текстовую подпись в редакторе видео",
        DrawHotkeyAction.ToolCursor => "Отключить рисование в редакторе видео",
        DrawHotkeyAction.ColorRed => "Переключиться на красный цвет (#FF3B30)",
        DrawHotkeyAction.ColorYellow => "Переключиться на жёлтый цвет (#FFD60A)",
        DrawHotkeyAction.ColorGreen => "Переключиться на зелёный цвет (#30D158)",
        DrawHotkeyAction.ColorCyan => "Переключиться на голубой цвет (#38BDF8)",
        DrawHotkeyAction.ColorWhite => "Переключиться на белый цвет (#FFFFFF)",
        DrawHotkeyAction.CycleColor => "Быстро перебрать палитру одной клавишей",
        DrawHotkeyAction.BrushThinner => "Сделать линию тоньше (также работает колесо мыши)",
        DrawHotkeyAction.BrushThicker => "Сделать линию толще (также работает колесо мыши)",
        DrawHotkeyAction.Undo => "Отменить последнюю линию или фигуру (в живой обводке также ПКМ)",
        DrawHotkeyAction.ClearAll => "Стереть все текущие рисунки с экрана",
        DrawHotkeyAction.ExitDrawMode => "Вернуть клики обратно в игру или приложение",
        _ => ""
    };
}
