using System;
using System.Collections.Generic;

namespace GgEditor;

// ===================== БУФЕР =====================
public sealed class Buffer
{
    public List<string> Lines { get; } = new() { "" };
    public int CurRow { get; set; }
    public int CurCol { get; set; }
    public int ScrollY { get; set; }
    public int DesiredCol { get; set; }
    public string? FilePath { get; set; }
    public bool IsDirty { get; private set; }

    public string CurrentLine => Lines[CurRow];
    public int LineCount => Lines.Count;

    public void MarkDirty() => IsDirty = true;
    public void ClearDirty() => IsDirty = false;

    public void InsertChar(char c)
    {
        Lines[CurRow] = Lines[CurRow].Insert(CurCol, c.ToString());
        CurCol++;
        MarkDirty();
    }

    public void InsertString(string s)
    {
        Lines[CurRow] = Lines[CurRow].Insert(CurCol, s);
        CurCol += s.Length;
        MarkDirty();
    }

    public void Backspace(int indentWidth, bool wasAutoPair)
    {
        if (CurCol > 0)
        {
            string line = Lines[CurRow];

            if (wasAutoPair && CurCol < line.Length && IsPair(line[CurCol - 1], line[CurCol]))
            {
                Lines[CurRow] = line.Remove(CurCol - 1, 2);
                CurCol--;
                MarkDirty();
                return;
            }

            bool onlySpacesLeft = true;
            for (int i = 0; i < CurCol; i++)
                if (line[i] != ' ') { onlySpacesLeft = false; break; }

            if (onlySpacesLeft)
            {
                int remove = CurCol % indentWidth;
                if (remove == 0) remove = Math.Min(indentWidth, CurCol);
                Lines[CurRow] = line.Remove(CurCol - remove, remove);
                CurCol -= remove;
            }
            else
            {
                Lines[CurRow] = line.Remove(CurCol - 1, 1);
                CurCol--;
            }
            MarkDirty();
        }
        else if (CurRow > 0)
        {
            int prevLen = Lines[CurRow - 1].Length;
            Lines[CurRow - 1] += Lines[CurRow];
            Lines.RemoveAt(CurRow);
            CurRow--;
            CurCol = prevLen;
            MarkDirty();
        }
    }

    private static bool IsPair(char l, char r) =>
        (l == '{' && r == '}') || (l == '(' && r == ')') ||
        (l == '[' && r == ']') || (l == '"' && r == '"') ||
        (l == '\'' && r == '\'');

    public void Delete()
    {
        string line = Lines[CurRow];
        if (CurCol < line.Length)
        {
            Lines[CurRow] = line.Remove(CurCol, 1);
            MarkDirty();
        }
        else if (CurRow < Lines.Count - 1)
        {
            Lines[CurRow] += Lines[CurRow + 1];
            Lines.RemoveAt(CurRow + 1);
            MarkDirty();
        }
    }

    public bool ExpandEmptyPair(int indentWidth)
    {
        string line = Lines[CurRow];
        if (CurCol <= 0 || CurCol >= line.Length) return false;

        char left = line[CurCol - 1];
        char right = line[CurCol];
        bool isPair = (left == '{' && right == '}') ||
                      (left == '(' && right == ')') ||
                      (left == '[' && right == ']');
        if (!isPair) return false;

        int baseIndent = 0;
        while (baseIndent < line.Length && line[baseIndent] == ' ') baseIndent++;

        string before = line[..CurCol];
        string after = line[CurCol..];
        string innerIndent = new(' ', baseIndent + indentWidth);
        string closingIndent = new(' ', baseIndent);

        Lines[CurRow] = before;
        Lines.Insert(CurRow + 1, innerIndent);
        Lines.Insert(CurRow + 2, closingIndent + after);

        CurRow += 1;
        CurCol = innerIndent.Length;
        MarkDirty();
        return true;
    }

    public void NewLine(int indentWidth)
    {
        string line = Lines[CurRow];
        string left = line[..CurCol];
        string right = line[CurCol..];

        int leftIndent = GetLeadingSpaces(left);
        int newIndent = leftIndent;

        string leftTrim = left.TrimEnd();
        string rightTrim = right.TrimStart(' ');

        bool opensBlock = leftTrim.EndsWith("{") || leftTrim.EndsWith("(") ||
                          leftTrim.EndsWith("[") || leftTrim.EndsWith("=>") ||
                          leftTrim.EndsWith(":");

        bool closesBlock = rightTrim.StartsWith("}") || rightTrim.StartsWith(")") ||
                           rightTrim.StartsWith("]");
        bool closesKeyword = StartsWithKeyword(rightTrim, "else") ||
                             StartsWithKeyword(rightTrim, "catch") ||
                             StartsWithKeyword(rightTrim, "finally");

        if (opensBlock)
        {
            int openParen = LastIndexOfAny(left, '(', '[');
            if (openParen >= 0 && (leftTrim.EndsWith("(") || leftTrim.EndsWith("[")))
                newIndent = openParen + 1;
            else
                newIndent = leftIndent + indentWidth;
        }

        if (closesBlock || closesKeyword)
        {
            int rightIndent = GetLeadingSpaces(right);
            newIndent = Math.Max(0, Math.Min(newIndent, rightIndent) - indentWidth);
        }

        string indentStr = new(' ', newIndent);
        Lines[CurRow] = left;
        Lines.Insert(CurRow + 1, indentStr + rightTrim);
        CurRow++;
        CurCol = indentStr.Length;
        MarkDirty();
    }

    public static bool StartsWithKeyword(string s, string kw)
    {
        if (s.Length < kw.Length) return false;
        if (!s.StartsWith(kw)) return false;
        if (s.Length == kw.Length) return true;
        char next = s[kw.Length];
        return !char.IsLetterOrDigit(next) && next != '_';
    }

    private static int LastIndexOfAny(string s, char a, char b)
    {
        for (int i = s.Length - 1; i >= 0; i--)
            if (s[i] == a || s[i] == b) return i;
        return -1;
    }

    private static int GetLeadingSpaces(string s)
    {
        int n = 0;
        while (n < s.Length && s[n] == ' ') n++;
        return n;
    }

    public void IndentLine(int indentWidth, bool shift)
    {
        string line = Lines[CurRow];
        if (!shift)
        {
            Lines[CurRow] = new string(' ', indentWidth) + line;
            CurCol += indentWidth;
        }
        else
        {
            int remove = 0;
            while (remove < indentWidth && remove < line.Length && line[remove] == ' ')
                remove++;
            Lines[CurRow] = line[remove..];
            CurCol = Math.Max(0, CurCol - remove);
        }
        MarkDirty();
    }

    public void SmartCloseBrace(int indentWidth)
    {
        string line = Lines[CurRow];

        if (CurCol < line.Length && line[CurCol] == '}')
        {
            CurCol++;
            return;
        }

        int leading = GetLeadingSpaces(line);
        bool onlySpacesBeforeCursor = true;
        for (int i = 0; i < CurCol; i++)
            if (line[i] != ' ') { onlySpacesBeforeCursor = false; break; }

        if (onlySpacesBeforeCursor && leading >= indentWidth)
        {
            Lines[CurRow] = line.Remove(0, indentWidth);
            CurCol = Math.Max(0, CurCol - indentWidth);
        }

        InsertChar('}');
    }

    public void FormatAll(int indentWidth)
    {
        int depth = 0;
        var result = new List<string>();
        bool inBlockComment = false;

        foreach (string rawLine in Lines)
        {
            string trimmed = StripLeadingSpaces(rawLine);
            if (trimmed.Length == 0) { result.Add(""); continue; }

            int lineDepth = depth;
            bool isCaseOrDefault = StartsWithKeyword(trimmed, "case") || StartsWithKeyword(trimmed, "default");
            bool startsClose = trimmed.StartsWith("}") || trimmed.StartsWith(")") ||
                               trimmed.StartsWith("]") || StartsWithKeyword(trimmed, "else") ||
                               StartsWithKeyword(trimmed, "catch") || StartsWithKeyword(trimmed, "finally");

            if (startsClose) lineDepth = Math.Max(0, lineDepth - 1);

            int indent = isCaseOrDefault
                ? Math.Max(0, depth - 1) * indentWidth
                : Math.Max(0, lineDepth) * indentWidth;

            result.Add(new string(' ', indent) + trimmed);

            depth = Math.Max(0, depth + CountBraceDelta(trimmed, ref inBlockComment));
        }

        Lines.Clear();
        Lines.AddRange(result);
        CurRow = Math.Clamp(CurRow, 0, Lines.Count - 1);
        CurCol = Math.Clamp(CurCol, 0, Lines[CurRow].Length);
        DesiredCol = CurCol;
        MarkDirty();
    }

    private static string StripLeadingSpaces(string s)
    {
        int n = 0;
        while (n < s.Length && s[n] == ' ') n++;
        return s[n..];
    }

    private static int CountBraceDelta(string s, ref bool inBlockComment)
    {
        int delta = 0;
        bool inStr = false, inChar = false;
        char quote = '\0';

        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];

            if (inBlockComment)
            {
                if (c == '*' && i + 1 < s.Length && s[i + 1] == '/') { inBlockComment = false; i++; }
                continue;
            }

            if (inStr)
            {
                if (c == '\\' && i + 1 < s.Length) { i++; continue; }
                if (c == quote) inStr = false;
                continue;
            }

            if (inChar)
            {
                if (c == '\\' && i + 1 < s.Length) { i++; continue; }
                if (c == '\'') inChar = false;
                continue;
            }

            if (c == '/' && i + 1 < s.Length)
            {
                if (s[i + 1] == '/') break;
                if (s[i + 1] == '*') { inBlockComment = true; i++; continue; }
            }

            if (c == '"') { inStr = true; quote = '"'; continue; }
            if (c == '\'') { inChar = true; continue; }

            if (c == '{' || c == '(' || c == '[') delta++;
            else if (c == '}' || c == ')' || c == ']') delta--;
        }
        return delta;
    }

    public static List<string> WrapLine(string line, int width)
    {
        var result = new List<string>();
        if (width <= 0) { result.Add(""); return result; }
        if (line.Length == 0) { result.Add(""); return result; }

        int pos = 0;
        while (pos < line.Length)
        {
            if (line.Length - pos <= width)
            {
                result.Add(line[pos..]);
                break;
            }

            int chunkEnd = pos + width;
            int breakAt = -1;
            for (int i = chunkEnd; i > pos; i--)
            {
                if (line[i - 1] == ' ') { breakAt = i; break; }
            }

            if (breakAt == -1 || breakAt == pos)
            {
                result.Add(line.Substring(pos, width));
                pos += width;
            }
            else
            {
                result.Add(line.Substring(pos, breakAt - pos));
                pos = breakAt;
            }
        }
        return result;
    }

    public int ScreenLinesOf(int logicalRow, int width)
    {
        if (width <= 0) return 1;
        if (Lines[logicalRow].Length == 0) return 1;
        return WrapLine(Lines[logicalRow], width).Count;
    }

    public void GetScreenPos(int width, out int screenIndex, out int screenCol)
    {
        screenIndex = 0;
        for (int i = 0; i < CurRow; i++)
            screenIndex += ScreenLinesOf(i, width);

        var parts = WrapLine(Lines[CurRow], width);
        int acc = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            int len = parts[i].Length;
            if (CurCol <= acc + len)
            {
                screenIndex += i;
                screenCol = CurCol - acc;
                return;
            }
            acc += len;
        }
        screenIndex += parts.Count - 1;
        screenCol = parts[^1].Length;
    }

    public void SetFromScreenPos(int screenIndex, int screenCol, int width)
    {
        int acc = 0;
        for (int i = 0; i < Lines.Count; i++)
        {
            int sl = ScreenLinesOf(i, width);
            if (acc + sl > screenIndex)
            {
                int offset = screenIndex - acc;
                var parts = WrapLine(Lines[i], width);
                CurRow = i;
                int logicalBase = 0;
                for (int k = 0; k < offset && k < parts.Count; k++)
                    logicalBase += parts[k].Length;
                int lineLen = parts[Math.Min(offset, parts.Count - 1)].Length;
                CurCol = logicalBase + Math.Min(screenCol, lineLen);
                return;
            }
            acc += sl;
        }
        CurRow = Lines.Count - 1;
        CurCol = Lines[CurRow].Length;
    }

    public int TotalScreenLines(int width)
    {
        int total = 0;
        for (int i = 0; i < Lines.Count; i++)
            total += ScreenLinesOf(i, width);
        return total;
    }
}

// ===================== PANE =====================
public sealed class Pane
{
    public Buffer Buf { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    public Pane(Buffer buf) { Buf = buf; }

    public int InnerWidth => Math.Max(1, Width - 1);
    public int InnerHeight => Math.Max(0, Height - 1);
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

// ===================== LAYOUT =====================
public sealed class Layout
{
    public List<Pane> Panes { get; } = new();
    public int ActiveIndex { get; private set; }
    public Pane Active => Panes[ActiveIndex];

    public void Apply(int n, int screenW, int screenH, List<Buffer> buffers)
    {
        n = Math.Clamp(n, 1, 5);
        while (buffers.Count < n) buffers.Add(new Buffer());

        var old = new List<Pane>(Panes);
        Panes.Clear();

        int bodyH = Math.Max(3, screenH);
        int W = Math.Max(10, screenW);

        Pane Get(int idx)
        {
            if (idx < old.Count) { old[idx].Buf = buffers[idx]; return old[idx]; }
            return new Pane(buffers[idx]);
        }

        switch (n)
        {
            case 1:
                {
                    var p = Get(0);
                    p.X = 0; p.Y = 0; p.Width = W; p.Height = bodyH;
                    Panes.Add(p);
                    break;
                }
            case 2:
                {
                    int leftW = Math.Max(5, W / 2 - 1);
                    int rightW = W - leftW - 1;
                    var p1 = Get(0);
                    p1.X = 0; p1.Y = 0; p1.Width = leftW; p1.Height = bodyH;
                    Panes.Add(p1);

                    var p2 = Get(1);
                    p2.X = leftW + 1; p2.Y = 0; p2.Width = Math.Max(1, rightW); p2.Height = bodyH;
                    Panes.Add(p2);
                    break;
                }
            case 3:
                {
                    int leftW = Math.Max(5, W / 2 - 1);
                    int rightW = W - leftW - 1;
                    int topH = bodyH / 2;
                    int botH = bodyH - topH - 1;
                    if (botH < 1) { topH = bodyH; botH = 0; }

                    var p1 = Get(0);
                    p1.X = 0; p1.Y = 0; p1.Width = leftW; p1.Height = bodyH;
                    Panes.Add(p1);

                    var p2 = Get(1);
                    p2.X = leftW + 1; p2.Y = 0; p2.Width = Math.Max(1, rightW); p2.Height = topH;
                    Panes.Add(p2);

                    if (botH >= 1)
                    {
                        var p3 = Get(2);
                        p3.X = leftW + 1; p3.Y = topH + 1; p3.Width = Math.Max(1, rightW); p3.Height = botH;
                        Panes.Add(p3);
                    }
                    break;
                }
            case 4:
                {
                    int leftW = Math.Max(5, W / 2 - 1);
                    int rightW = W - leftW - 1;
                    int topH = Math.Max(1, bodyH / 2 - 1);
                    int botH = Math.Max(1, bodyH - topH - 1);

                    var p1 = Get(0);
                    p1.X = 0; p1.Y = 0; p1.Width = leftW; p1.Height = topH;
                    Panes.Add(p1);

                    var p2 = Get(1);
                    p2.X = leftW + 1; p2.Y = 0; p2.Width = Math.Max(1, rightW); p2.Height = topH;
                    Panes.Add(p2);

                    var p3 = Get(2);
                    p3.X = 0; p3.Y = topH + 1; p3.Width = leftW; p3.Height = botH;
                    Panes.Add(p3);

                    var p4 = Get(3);
                    p4.X = leftW + 1; p4.Y = topH + 1; p4.Width = Math.Max(1, rightW); p4.Height = botH;
                    Panes.Add(p4);
                    break;
                }
            case 5:
                {
                    int leftW = Math.Max(5, W / 2 - 1);
                    int rightW = W - leftW - 1;
                    int topH = Math.Max(2, (bodyH * 2) / 3);
                    int midH = Math.Max(1, topH / 2 - 1);
                    int midH2 = Math.Max(1, topH - midH - 1);
                    int botH = Math.Max(1, bodyH - topH - 1);

                    var p1 = Get(0);
                    p1.X = 0; p1.Y = 0; p1.Width = leftW; p1.Height = midH;
                    Panes.Add(p1);

                    var p2 = Get(1);
                    p2.X = leftW + 1; p2.Y = 0; p2.Width = Math.Max(1, rightW); p2.Height = midH;
                    Panes.Add(p2);

                    var p3 = Get(2);
                    p3.X = 0; p3.Y = midH + 1; p3.Width = leftW; p3.Height = midH2;
                    Panes.Add(p3);

                    var p4 = Get(3);
                    p4.X = leftW + 1; p4.Y = midH + 1; p4.Width = Math.Max(1, rightW); p4.Height = midH2;
                    Panes.Add(p4);

                    var p5 = Get(4);
                    p5.X = 0; p5.Y = topH + 1; p5.Width = W; p5.Height = botH;
                    Panes.Add(p5);
                    break;
                }
        }

        if (ActiveIndex >= Panes.Count) ActiveIndex = 0;
    }

    public void MoveActive(int dx, int dy)
    {
        if (Panes.Count <= 1) return;
        var cur = Active;

        int best = -1;
        int bestPrimary = int.MaxValue;
        int bestSecondary = int.MaxValue;

        for (int i = 0; i < Panes.Count; i++)
        {
            if (i == ActiveIndex) continue;
            var p = Panes[i];

            if (dx != 0)
            {
                bool okDir = dx < 0 ? (p.Right <= cur.X) : (p.X >= cur.Right);
                if (!okDir) continue;

                int overlap = Overlap(cur.Y, cur.Bottom, p.Y, p.Bottom);
                if (overlap <= 0) continue;

                int primary = dx < 0 ? cur.X - p.Right : p.X - cur.Right;
                int secondary = Math.Abs((p.Y + p.Height / 2) - (cur.Y + cur.Height / 2));

                if (primary < bestPrimary ||
                    (primary == bestPrimary && secondary < bestSecondary))
                {
                    bestPrimary = primary;
                    bestSecondary = secondary;
                    best = i;
                }
            }
            else if (dy != 0)
            {
                bool okDir = dy < 0 ? (p.Bottom <= cur.Y) : (p.Y >= cur.Bottom);
                if (!okDir) continue;

                int overlap = Overlap(cur.X, cur.Right, p.X, p.Right);
                if (overlap <= 0) continue;

                int primary = dy < 0 ? cur.Y - p.Bottom : p.Y - cur.Bottom;
                int secondary = Math.Abs((p.X + p.Width / 2) - (cur.X + cur.Width / 2));

                if (primary < bestPrimary ||
                    (primary == bestPrimary && secondary < bestSecondary))
                {
                    bestPrimary = primary;
                    bestSecondary = secondary;
                    best = i;
                }
            }
        }

        if (best >= 0) ActiveIndex = best;
    }

    private static int Overlap(int a1, int a2, int b1, int b2)
    {
        int lo = Math.Max(a1, b1);
        int hi = Math.Min(a2, b2);
        return hi - lo;
    }

    public void CycleNext()
    {
        if (Panes.Count == 0) return;
        ActiveIndex = (ActiveIndex + 1) % Panes.Count;
    }

    public void SetActive(int idx)
    {
        if (idx >= 0 && idx < Panes.Count) ActiveIndex = idx;
    }
}
