using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace GgEditor;

public sealed class Editor
{
    private readonly List<Buffer> _buffers = new();
    private readonly Layout _layout = new();
    private readonly Renderer _renderer;
    private readonly int _indent = 4;
    private const string Title = "gg 1.0";
    private bool _lastWasAutoPair;

    public Editor()
    {
        _buffers.Add(new Buffer());
        _renderer = new Renderer(_layout);
    }

    public void Run()
    {
        try
        {
            Console.CursorVisible = true;
            Console.BackgroundColor = ConsoleColor.Black;
            Console.ForegroundColor = ConsoleColor.DarkGreen;
            Console.Clear();
        }
        catch { }

        _layout.Apply(1, Console.WindowWidth, Math.Max(1, Console.WindowHeight - 1), _buffers);

        int lastW = Console.WindowWidth;
        int lastH = Console.WindowHeight;

        while (true)
        {
            int w, h;
            try { w = Console.WindowWidth; h = Console.WindowHeight; }
            catch { break; }

            if (w != lastW || h != lastH)
            {
                _layout.Apply(_layout.Panes.Count, w, Math.Max(1, h - 1), _buffers);
                try { Console.Clear(); } catch { }
                lastW = w;
                lastH = h;
            }

            _renderer.Draw(StatusText(w));

            var key = Console.ReadKey(true);
            if (!HandleKey(key))
                break;

            Thread.Sleep(8);
        }
    }

    private string StatusText(int w)
    {
        if (_layout.Panes.Count == 0) return Title;
        var b = _layout.Active.Buf;
        string left = $" {Title}  win {_layout.ActiveIndex + 1}/{_layout.Panes.Count}  Ln {b.CurRow + 1}, Col {b.CurCol + 1} ";
        string right = " F2 windows  Ctrl+Tab/arrows switch  Ctrl+Shift+F format  Ctrl+S save  Esc exit ";
        if (left.Length + right.Length >= w) return left.Length > w ? left[..w] : left;
        return left + new string(' ', w - left.Length - right.Length) + right;
    }

    private bool HandleKey(ConsoleKeyInfo key)
    {
        bool isCtrl = (key.Modifiers & ConsoleModifiers.Control) != 0;
        bool isShift = (key.Modifiers & ConsoleModifiers.Shift) != 0;

        if (isCtrl && key.Key == ConsoleKey.Tab) { _layout.CycleNext(); return true; }
        if (isCtrl && key.Key == ConsoleKey.LeftArrow) { _layout.MoveActive(-1, 0); return true; }
        if (isCtrl && key.Key == ConsoleKey.RightArrow) { _layout.MoveActive(1, 0); return true; }
        if (isCtrl && key.Key == ConsoleKey.UpArrow) { _layout.MoveActive(0, -1); return true; }
        if (isCtrl && key.Key == ConsoleKey.DownArrow) { _layout.MoveActive(0, 1); return true; }

        if (isCtrl && key.Key >= ConsoleKey.D1 && key.Key <= ConsoleKey.D5)
        {
            _layout.SetActive(key.Key - ConsoleKey.D1);
            return true;
        }

        if (isCtrl && isShift && key.Key == ConsoleKey.F)
        {
            _layout.Active.Buf.FormatAll(_indent);
            return true;
        }

        if (isCtrl && key.Key == ConsoleKey.S) { SaveActive(); return true; }
        if (key.Key == ConsoleKey.F2) { WindowCommand(); return true; }
        if (key.Key == ConsoleKey.Escape) return false;

        var buf = _layout.Active.Buf;
        int panMaxX = _layout.Active.InnerWidth;

        switch (key.Key)
        {
            case ConsoleKey.LeftArrow:
                _lastWasAutoPair = false;
                if (buf.CurCol > 0) buf.CurCol--;
                else if (buf.CurRow > 0) { buf.CurRow--; buf.CurCol = buf.CurrentLine.Length; }
                buf.DesiredCol = buf.CurCol;
                return true;

            case ConsoleKey.RightArrow:
                _lastWasAutoPair = false;
                if (buf.CurCol < buf.CurrentLine.Length) buf.CurCol++;
                else if (buf.CurRow < buf.LineCount - 1) { buf.CurRow++; buf.CurCol = 0; }
                buf.DesiredCol = buf.CurCol;
                return true;

            case ConsoleKey.UpArrow:
                _lastWasAutoPair = false;
                MoveVertical(buf, -1, panMaxX);
                return true;

            case ConsoleKey.DownArrow:
                _lastWasAutoPair = false;
                MoveVertical(buf, +1, panMaxX);
                return true;

            case ConsoleKey.Home:
                _lastWasAutoPair = false;
                buf.CurCol = 0;
                buf.DesiredCol = 0;
                return true;

            case ConsoleKey.End:
                _lastWasAutoPair = false;
                buf.CurCol = buf.CurrentLine.Length;
                buf.DesiredCol = buf.CurCol;
                return true;

            case ConsoleKey.Enter:
                _lastWasAutoPair = false;
                if (!buf.ExpandEmptyPair(_indent))
                    buf.NewLine(_indent);
                buf.DesiredCol = buf.CurCol;
                return true;

            case ConsoleKey.Backspace:
                buf.Backspace(_indent, _lastWasAutoPair);
                _lastWasAutoPair = false;
                buf.DesiredCol = buf.CurCol;
                return true;

            case ConsoleKey.Delete:
                _lastWasAutoPair = false;
                buf.Delete();
                return true;

            case ConsoleKey.Tab:
                _lastWasAutoPair = false;
                buf.IndentLine(_indent, isShift);
                buf.DesiredCol = buf.CurCol;
                return true;
        }

        if (!isCtrl && key.KeyChar == '}')
        {
            _lastWasAutoPair = false;
            buf.SmartCloseBrace(_indent);
            buf.DesiredCol = buf.CurCol;
            return true;
        }

        if (!isCtrl && TryAutoPair(buf, key.KeyChar))
        {
            _lastWasAutoPair = true;
            return true;
        }

        if (!char.IsControl(key.KeyChar))
        {
            _lastWasAutoPair = false;
            buf.InsertChar(key.KeyChar);
            buf.DesiredCol = buf.CurCol;
        }
        return true;
    }

    private bool TryAutoPair(Buffer buf, char c)
    {
        string? close = null;
        bool expandBlock = false;
        switch (c)
        {
            case '"': close = "\""; break;
            case '\'': close = "'"; break;
            case '{': close = "}"; expandBlock = true; break;
            case '(': close = ")"; break;
            case '[': close = "]"; break;
        }
        if (close == null) return false;

        if (_lastWasAutoPair &&
            buf.CurCol < buf.CurrentLine.Length &&
            buf.CurrentLine[buf.CurCol].ToString() == close)
        {
            buf.CurCol++;
            buf.DesiredCol = buf.CurCol;
            return true;
        }

        if (expandBlock)
        {
            string line = buf.CurrentLine;
            int baseIndent = 0;
            while (baseIndent < line.Length && line[baseIndent] == ' ') baseIndent++;

            string right = line[buf.CurCol..];
            if (right.TrimStart().StartsWith("}"))
            {
                buf.InsertChar('{');
                return true;
            }

            string left = line[..buf.CurCol];

            buf.Lines[buf.CurRow] = left + "{";
            string inner = new(' ', baseIndent + _indent);
            string closing = new string(' ', baseIndent) + "}" + right;
            buf.Lines.Insert(buf.CurRow + 1, inner);
            buf.Lines.Insert(buf.CurRow + 2, closing);
            buf.CurRow += 1;
            buf.CurCol = inner.Length;
            buf.MarkDirty();
        }
        else
        {
            buf.InsertString(c.ToString() + close);
            buf.CurCol--;
        }

        buf.DesiredCol = buf.CurCol;
        return true;
    }

    private void MoveVertical(Buffer buf, int dir, int width)
    {
        buf.GetScreenPos(width, out int si, out int sc);
        int target = si + dir;
        if (target < 0) { buf.CurRow = 0; buf.CurCol = 0; buf.DesiredCol = 0; return; }
        int total = buf.TotalScreenLines(width);
        if (target >= total)
        {
            buf.CurRow = buf.LineCount - 1;
            buf.CurCol = buf.CurrentLine.Length;
            buf.DesiredCol = buf.CurCol;
            return;
        }
        buf.SetFromScreenPos(target, buf.DesiredCol > 0 ? buf.DesiredCol : sc, width);
        if (buf.DesiredCol <= buf.CurrentLine.Length)
            buf.CurCol = buf.DesiredCol;
    }

    private void SaveActive()
    {
        var b = _layout.Active.Buf;
        if (b.FilePath == null) return;
        try
        {
            File.WriteAllLines(b.FilePath, b.Lines);
            b.ClearDirty();
        }
        catch { }
    }

    private void WindowCommand()
    {
        string? cmd = Prompt("M-x: ");
        if (cmd == null) return;
        cmd = cmd.Trim();
        if (cmd != "window" && cmd != "w") return;

        string? num = Prompt("Number of windows (1-5): ");
        if (num == null) return;
        if (!int.TryParse(num.Trim(), out int n)) return;
        if (n < 1 || n > 5) return;

        _layout.Apply(n, Console.WindowWidth, Math.Max(1, Console.WindowHeight - 1), _buffers);
        try { Console.Clear(); } catch { }
    }

    private string? Prompt(string label)
    {
        int h, w;
        try { h = Console.WindowHeight; w = Console.WindowWidth; }
        catch { return null; }
        if (w < 2 || h < 2) return null;
        int maxX = w - 1;

        string lbl = label.Length > maxX ? label[..maxX] : label;
        Console.SetCursorPosition(0, h - 1);
        Console.Write(lbl.PadRight(maxX));

        var sb = new StringBuilder();
        while (true)
        {
            var k = Console.ReadKey(true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Escape) return null;
            if (k.Key == ConsoleKey.Backspace && sb.Length > 0)
            {
                sb.Length--;
                int x = Math.Clamp(lbl.Length + sb.Length, 0, maxX - 1);
                Console.SetCursorPosition(x, h - 1);
                Console.Write(' ');
                Console.SetCursorPosition(x, h - 1);
                continue;
            }
            if (!char.IsControl(k.KeyChar) && lbl.Length + sb.Length < maxX)
            {
                sb.Append(k.KeyChar);
                int x = Math.Clamp(lbl.Length + sb.Length - 1, 0, maxX - 1);
                Console.SetCursorPosition(x, h - 1);
                Console.Write(k.KeyChar);
            }
        }
        Console.SetCursorPosition(0, h - 1);
        Console.Write(new string(' ', maxX));
        return sb.ToString();
    }
}

// ===================== ТОЧКА ВХОДА =====================
internal static class Program
{
    private static void Main()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        new Editor().Run();
    }
}
