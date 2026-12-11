using System;
using System.Collections.Generic;
using System.IO;

namespace GgEditor;

public sealed class Renderer
{
    private readonly Layout _layout;

    public Renderer(Layout layout) { _layout = layout; }

    public void Draw(string status)
    {
        int w, h;
        try { w = Console.WindowWidth; h = Console.WindowHeight; }
        catch { return; }
        if (w < 2 || h < 2) return;

        try { Console.CursorVisible = false; } catch { }

        Console.ForegroundColor = ConsoleColor.DarkGreen;
        Console.BackgroundColor = ConsoleColor.Black;

        int bodyH = Math.Max(1, h - 1);

        var act = _layout.Active;
        int actMaxX = act.InnerWidth;
        int actInnerH = act.InnerHeight;
        act.Buf.GetScreenPos(actMaxX, out int curSI, out int curSC);
        if (curSI < act.Buf.ScrollY) act.Buf.ScrollY = curSI;
        if (curSI >= act.Buf.ScrollY + actInnerH) act.Buf.ScrollY = curSI - actInnerH + 1;
        if (act.Buf.ScrollY < 0) act.Buf.ScrollY = 0;

        for (int i = 0; i < _layout.Panes.Count; i++)
            DrawPane(_layout.Panes[i], i);

        DrawBorders(w, bodyH);

        int maxX = w - 1;
        string st = status.Length > maxX ? status[..maxX] : status;
        Console.SetCursorPosition(0, h - 1);
        Console.Write(st.PadRight(maxX));

        int cursorY = act.Y + 1 + Math.Clamp(curSI - act.Buf.ScrollY, 0, actInnerH - 1);
        int cursorX = act.X + Math.Clamp(curSC, 0, actMaxX - 1);
        cursorX = Math.Clamp(cursorX, 0, w - 2);
        cursorY = Math.Clamp(cursorY, 0, bodyH - 1);
        try { Console.SetCursorPosition(cursorX, cursorY); } catch { }
        try { Console.CursorVisible = true; } catch { }
    }

    private void DrawPane(Pane p, int index)
    {
        if (p.Width <= 0 || p.Height <= 0) return;

        int panMaxX = p.InnerWidth;
        int innerH = p.InnerHeight;

        string label = $" [{index + 1}] ";
        if (p.Buf.FilePath != null)
        {
            string fn = Path.GetFileName(p.Buf.FilePath);
            label += fn + (p.Buf.IsDirty ? "*" : "") + " ";
        }
        else
        {
            label += "(untitled)" + (p.Buf.IsDirty ? "*" : "") + " ";
        }
        if (label.Length > panMaxX) label = label[..panMaxX];
        Console.SetCursorPosition(p.X, p.Y);
        Console.Write(label.PadRight(panMaxX));

        var screen = new List<string>();
        foreach (var line in p.Buf.Lines)
            screen.AddRange(Buffer.WrapLine(line, panMaxX));

        int scroll = Math.Max(0, p.Buf.ScrollY);

        for (int row = 0; row < innerH; row++)
        {
            int idx = scroll + row;
            string text = idx < screen.Count ? screen[idx] : "";
            if (text.Length > panMaxX) text = text[..panMaxX];
            text = text.PadRight(panMaxX);

            Console.SetCursorPosition(p.X, p.Y + 1 + row);
            Console.Write(text);
        }
    }

    private void DrawBorders(int w, int bodyH)
    {
        var hs = new Dictionary<int, List<(int x1, int x2)>>();
        for (int i = 0; i < _layout.Panes.Count; i++)
        {
            for (int j = i + 1; j < _layout.Panes.Count; j++)
            {
                var a = _layout.Panes[i];
                var b = _layout.Panes[j];

                if (Math.Abs(a.Bottom - b.Y) == 1 || Math.Abs(b.Bottom - a.Y) == 1)
                {
                    int y = Math.Min(a.Bottom, b.Y);
                    if (y <= 0 || y >= bodyH) continue;
                    int x1 = Math.Max(a.X, b.X);
                    int x2 = Math.Min(a.Right, b.Right) - 1;
                    if (x2 < x1) continue;
                    if (!hs.ContainsKey(y)) hs[y] = new();
                    hs[y].Add((x1, x2));
                }
            }
        }
        foreach (var kv in hs)
        {
            int y = kv.Key;
            foreach (var (x1, x2) in kv.Value)
            {
                for (int x = x1; x <= x2 && x < w - 1; x++)
                {
                    Console.SetCursorPosition(x, y);
                    Console.Write('-');
                }
            }
        }

        var xs = new HashSet<int>();
        foreach (var p in _layout.Panes)
        {
            int right = p.Right;
            if (right > 0 && right < w - 1) xs.Add(right);
        }
        foreach (int x in xs)
        {
            for (int y = 0; y < bodyH; y++)
            {
                Console.SetCursorPosition(x, y);
                Console.Write('|');
            }
        }
    }
}
