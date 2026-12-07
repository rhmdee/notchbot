using System.Globalization;

namespace NotchBot.Core.Modules;

public sealed record AppShortcut(string Name, string Path);

public abstract record ParsedCommand(string Badge, string Title, string Hint);
public sealed record AgentPromptCommand(string Prompt)
    : ParsedCommand("AGENT", $"Send prompt: {Prompt}", "Enter");
public sealed record MathResultCommand(string Expression, double Result, string Formatted)
    : ParsedCommand("CALC", $"{Expression} = {Formatted}", "Copy");
public sealed record TimerCommand(TimeSpan Duration)
    : ParsedCommand("TIMER", $"Start timer ({(int)Duration.TotalMinutes}m)", "Enter");
public sealed record SystemControlCommand(string Action, int? Value = null)
    : ParsedCommand("SYS", Value.HasValue ? $"{Action} {Value}%" : Action, "Enter");
public sealed record LaunchAppCommand(AppShortcut Shortcut)
    : ParsedCommand("APP", Shortcut.Name, "Launch");

public static class CommandParser
{
    public static IReadOnlyList<ParsedCommand> Parse(string rawInput, IReadOnlyList<AppShortcut> apps)
    {
        var input = (rawInput ?? string.Empty).Trim();
        var results = new List<ParsedCommand>();
        if (string.IsNullOrEmpty(input))
        {
            return results;
        }

        // 1. Agent prompt (`> <instruction>`)
        if (input.StartsWith('>'))
        {
            var prompt = input[1..].Trim();
            if (!string.IsNullOrEmpty(prompt))
            {
                results.Add(new AgentPromptCommand(prompt));
            }
            return results;
        }

        // 2. Inline safe calculator (`= ...` or pure arithmetic expression)
        var mathExpr = input.StartsWith('=') ? input[1..].Trim() : input;
        if ((input.StartsWith('=') || LooksLikeMath(mathExpr)) && SafeMathEvaluator.TryEvaluate(mathExpr, out var val))
        {
            var formatted = Math.Abs(val - Math.Round(val)) < 1e-9
                ? Math.Round(val).ToString("N0", CultureInfo.InvariantCulture)
                : val.ToString("0.####", CultureInfo.InvariantCulture);
            results.Add(new MathResultCommand(mathExpr, val, formatted));
        }

        // 3. Quick Timer (`timer 10m`, `timer 5`, `pomo`)
        var lower = input.ToLowerInvariant();
        if (lower is "pomo" or "pomodoro")
        {
            results.Add(new TimerCommand(TimeSpan.FromMinutes(25)));
        }
        else if (lower.StartsWith("timer "))
        {
            var arg = lower[6..].Trim().TrimEnd('m');
            if (int.TryParse(arg, out var mins) && mins > 0 && mins <= 480)
            {
                results.Add(new TimerCommand(TimeSpan.FromMinutes(mins)));
            }
        }

        // 4. System Controls (`vol 50`, `mute`, `bright 80`, `lock`, `sleep`)
        if (lower == "mute")
            results.Add(new SystemControlCommand("Mute"));
        else if (lower == "lock")
            results.Add(new SystemControlCommand("Lock"));
        else if (lower == "sleep")
            results.Add(new SystemControlCommand("Sleep"));
        else if (lower.StartsWith("vol ") && int.TryParse(lower[4..].Trim().TrimEnd('%'), out var vol))
            results.Add(new SystemControlCommand("Volume", Math.Clamp(vol, 0, 100)));
        else if (lower.StartsWith("bright ") && int.TryParse(lower[7..].Trim().TrimEnd('%'), out var br))
            results.Add(new SystemControlCommand("Brightness", Math.Clamp(br, 0, 100)));

        // 5. Fuzzy App Launcher
        if (apps.Count > 0)
        {
            var matches = apps
                .Select(a => (App: a, Score: FuzzyScore(a.Name, input)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.App.Name.Length)
                .Take(5);

            foreach (var m in matches)
            {
                results.Add(new LaunchAppCommand(m.App));
            }
        }

        return results;
    }

    private static bool LooksLikeMath(string s) =>
        s.Length >= 3 && s.Any(char.IsDigit) && s.Any(c => c is '+' or '-' or '*' or '/' or '(' or ')');

    private static int FuzzyScore(string candidate, string query)
    {
        if (candidate.Equals(query, StringComparison.OrdinalIgnoreCase)) return 100;
        if (candidate.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 80;
        if (candidate.Contains(query, StringComparison.OrdinalIgnoreCase)) return 60;

        // Subsequence match
        int qi = 0;
        for (int ci = 0; ci < candidate.Length && qi < query.Length; ci++)
        {
            if (char.ToLowerInvariant(candidate[ci]) == char.ToLowerInvariant(query[qi]))
                qi++;
        }
        return qi == query.Length ? 30 : 0;
    }
}

/// <summary>
/// Safe recursive-descent arithmetic evaluator (+, -, *, /, parentheses). Zero code execution surface.
/// </summary>
public static class SafeMathEvaluator
{
    public static bool TryEvaluate(string expr, out double result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(expr) || expr.Length > 128) return false;

        int pos = 0;
        if (!TryParseAddSub(expr, ref pos, out var val)) return false;
        SkipSpaces(expr, ref pos);
        if (pos != expr.Length || double.IsNaN(val) || double.IsInfinity(val)) return false;

        result = val;
        return true;
    }

    private static bool TryParseAddSub(string s, ref int pos, out double val)
    {
        if (!TryParseMulDiv(s, ref pos, out val)) return false;
        while (true)
        {
            SkipSpaces(s, ref pos);
            if (pos >= s.Length) break;
            char op = s[pos];
            if (op != '+' && op != '-') break;
            pos++;
            if (!TryParseMulDiv(s, ref pos, out var rhs)) return false;
            val = op == '+' ? val + rhs : val - rhs;
        }
        return true;
    }

    private static bool TryParseMulDiv(string s, ref int pos, out double val)
    {
        if (!TryParseUnary(s, ref pos, out val)) return false;
        while (true)
        {
            SkipSpaces(s, ref pos);
            if (pos >= s.Length) break;
            char op = s[pos];
            if (op != '*' && op != '/') break;
            pos++;
            if (!TryParseUnary(s, ref pos, out var rhs)) return false;
            if (op == '/' && Math.Abs(rhs) < 1e-12) return false;
            val = op == '*' ? val * rhs : val / rhs;
        }
        return true;
    }

    private static bool TryParseUnary(string s, ref int pos, out double val)
    {
        SkipSpaces(s, ref pos);
        if (pos < s.Length && s[pos] == '-')
        {
            pos++;
            if (!TryParseUnary(s, ref pos, out val)) return false;
            val = -val;
            return true;
        }
        if (pos < s.Length && s[pos] == '+')
        {
            pos++;
            return TryParseUnary(s, ref pos, out val);
        }
        return TryParsePrimary(s, ref pos, out val);
    }

    private static bool TryParsePrimary(string s, ref int pos, out double val)
    {
        val = 0;
        SkipSpaces(s, ref pos);
        if (pos >= s.Length) return false;

        if (s[pos] == '(')
        {
            pos++;
            if (!TryParseAddSub(s, ref pos, out val)) return false;
            SkipSpaces(s, ref pos);
            if (pos >= s.Length || s[pos] != ')') return false;
            pos++;
            return true;
        }

        int start = pos;
        bool hasDot = false;
        while (pos < s.Length && (char.IsDigit(s[pos]) || (!hasDot && s[pos] == '.')))
        {
            if (s[pos] == '.') hasDot = true;
            pos++;
        }

        if (pos == start) return false;
        return double.TryParse(s[start..pos], NumberStyles.Float, CultureInfo.InvariantCulture, out val);
    }

    private static void SkipSpaces(string s, ref int pos)
    {
        while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
    }
}
