using System.Globalization;
using System.Text;

namespace ClipNest.Core.Launcher;

/// <summary>A small, safe arithmetic evaluator for the launcher (no variables, no code execution).</summary>
public static class Calculator
{
    private static readonly string[] Functions = ["sqrt", "abs", "sin", "cos", "tan", "ln", "log", "round", "floor", "ceil"];

    // The launcher runs this on every keystroke of arbitrary (pasted) input: bound length and nesting so it can never overflow the stack.
    private const int MaxLength = 200;
    private const int MaxDepth = 64;

    public static bool LooksLikeExpression(string text)
    {
        var s = Normalize(text);
        if (s.Length == 0 || s.Length > MaxLength || !s.Any(char.IsDigit)) return false;
        var hasOperator = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (char.IsDigit(c) || c is '.' or ' ') continue;
            if (c is '+' or '-' or '*' or '/' or '%' or '^' or '(' or ')')
            {
                hasOperator = true;
                continue;
            }
            if (char.IsLetter(c))
            {
                var start = i;
                while (i + 1 < s.Length && char.IsLetter(s[i + 1])) i++;
                var name = s[start..(i + 1)];
                if (name is not ("pi" or "e") && !Functions.Contains(name)) return false;
                hasOperator = true;
                continue;
            }
            return false;
        }
        return hasOperator && TryEvaluateNormalized(s, out _);
    }

    public static bool TryEvaluate(string text, out double value) => TryEvaluateNormalized(Normalize(text), out value);

    private static bool TryEvaluateNormalized(string s, out double value)
    {
        value = 0;
        if (s.Length > MaxLength) return false;
        var parser = new Parser(s);
        try
        {
            if (parser.AtEnd) return false;
            value = parser.Expression();
            return parser.AtEnd && double.IsFinite(value);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static string Format(double value)
    {
        var rounded = Math.Round(value, 10);
        if (rounded == 0) rounded = 0; // normalizes -0
        return Math.Abs(rounded) >= 1e15 ? rounded.ToString("0.##########E+0", CultureInfo.InvariantCulture)
            : rounded.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text.Trim().TrimEnd('=', '＝').Trim())
        {
            var c = raw switch
            {
                '（' => '(', '）' => ')', '＋' => '+', '－' or '−' => '-', '×' or '＊' or '·' => '*', '÷' or '／' => '/',
                '％' => '%', '＾' => '^', '。' => '.',
                _ => raw,
            };
            sb.Append(char.ToLowerInvariant(c));
        }
        // "1,234.5" → "1234.5" (only commas between digits)
        for (var i = sb.Length - 2; i > 0; i--)
        {
            if (sb[i] == ',' && char.IsDigit(sb[i - 1]) && char.IsDigit(sb[i + 1])) sb.Remove(i, 1);
        }
        return sb.ToString();
    }

    private sealed class Parser(string s)
    {
        private int _pos;
        private int _depth;

        private void Enter()
        {
            if (++_depth > MaxDepth) throw new FormatException("nested too deeply");
        }

        public bool AtEnd
        {
            get
            {
                SkipSpaces();
                return _pos >= s.Length;
            }
        }

        public double Expression()
        {
            var v = Term();
            while (true)
            {
                if (Eat('+')) v += Term();
                else if (Eat('-')) v -= Term();
                else return v;
            }
        }

        private double Term()
        {
            var v = Power();
            while (true)
            {
                if (Eat('*')) v *= Power();
                else if (Eat('/'))
                {
                    var d = Power();
                    if (d == 0) throw new FormatException("division by zero");
                    v /= d;
                }
                else if (Eat('%'))
                {
                    var d = Power();
                    if (d == 0) throw new FormatException("division by zero");
                    v %= d;
                }
                else return v;
            }
        }

        private double Power()
        {
            var v = Unary();
            return Eat('^') ? Math.Pow(v, PowerOperand()) : v;
        }

        // The exponent binds tighter than unary minus on the left ("-2^2" = -4) but may itself be negative ("2^-1").
        private double PowerOperand()
        {
            Enter();
            try
            {
                if (Eat('-')) return -PowerOperand();
                if (Eat('+')) return PowerOperand();
                var v = Primary();
                return Eat('^') ? Math.Pow(v, PowerOperand()) : v;
            }
            finally
            {
                _depth--;
            }
        }

        private double Unary()
        {
            // Only sign recursion counts here; parentheses are counted in Primary.
            var negate = Eat('-');
            if (negate || Eat('+'))
            {
                Enter();
                var v = Power();
                _depth--;
                return negate ? -v : v;
            }
            return Primary();
        }

        private double Primary()
        {
            SkipSpaces();
            if (Eat('('))
            {
                Enter();
                var v = Expression();
                if (!Eat(')')) throw new FormatException("missing )");
                _depth--;
                return v;
            }
            if (_pos < s.Length && (char.IsDigit(s[_pos]) || s[_pos] == '.'))
            {
                var start = _pos;
                while (_pos < s.Length && (char.IsDigit(s[_pos]) || s[_pos] == '.')) _pos++;
                if (!double.TryParse(s.AsSpan(start, _pos - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n))
                    throw new FormatException("bad number");
                return n;
            }
            if (_pos < s.Length && char.IsLetter(s[_pos]))
            {
                var start = _pos;
                while (_pos < s.Length && char.IsLetter(s[_pos])) _pos++;
                var name = s[start.._pos];
                switch (name)
                {
                    case "pi": return Math.PI;
                    case "e": return Math.E;
                }
                if (!Eat('(')) throw new FormatException("function needs (");
                Enter();
                var arg = Expression();
                if (!Eat(')')) throw new FormatException("missing )");
                _depth--;
                return name switch
                {
                    "sqrt" => arg < 0 ? throw new FormatException("sqrt of negative") : Math.Sqrt(arg),
                    "abs" => Math.Abs(arg),
                    "sin" => Math.Sin(arg),
                    "cos" => Math.Cos(arg),
                    "tan" => Math.Tan(arg),
                    "ln" => Math.Log(arg),
                    "log" => Math.Log10(arg),
                    "round" => Math.Round(arg, MidpointRounding.AwayFromZero),
                    "floor" => Math.Floor(arg),
                    "ceil" => Math.Ceiling(arg),
                    _ => throw new FormatException("unknown function " + name),
                };
            }
            throw new FormatException("unexpected input");
        }

        private bool Eat(char c)
        {
            SkipSpaces();
            if (_pos >= s.Length || s[_pos] != c) return false;
            _pos++;
            return true;
        }

        private void SkipSpaces()
        {
            while (_pos < s.Length && s[_pos] == ' ') _pos++;
        }
    }
}
