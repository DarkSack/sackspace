using System.Globalization;

namespace SackSpace.Core.Widgets;

/// <summary>
/// The calculator widget's arithmetic: + − × ÷ ^, parentheses, unary minus and a postfix %
/// («200*10%» is 20). Decimals with a dot or a comma. Nothing else is evaluated.
/// </summary>
public static class Calculator
{
    /// <summary>The value, or null if the text is not a complete expression or the result is not a number.</summary>
    public static double? Evaluate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200) return null;
        var p = new Parser(text.Replace('×', '*').Replace('x', '*').Replace('X', '*').Replace('÷', '/').Replace('−', '-'));
        try
        {
            var v = p.Sum();
            p.Skip();
            return p.AtEnd && double.IsFinite(v) ? v : null;
        }
        catch (FormatException) { return null; }
    }

    /// <summary>Up to 10 decimals, without trailing zeros, in the user's culture.</summary>
    public static string Format(double v, CultureInfo culture) =>
        Math.Abs(v) >= 1e15 || (v != 0 && Math.Abs(v) < 1e-10) ? v.ToString("0.#####E+0", culture) : Math.Round(v, 10).ToString("#,0.##########", culture);

    private sealed class Parser(string s)
    {
        private int _i;
        private int _depth;

        public bool AtEnd => _i >= s.Length;

        public void Skip() { while (_i < s.Length && char.IsWhiteSpace(s[_i])) _i++; }

        private bool Eat(char c)
        {
            Skip();
            if (_i < s.Length && s[_i] == c) { _i++; return true; }
            return false;
        }

        public double Sum()
        {
            var v = Product();
            while (true)
            {
                if (Eat('+')) v += Percent(v, Product());
                else if (Eat('-')) v -= Percent(v, Product());
                else return v;
            }
        }

        // «100 + 10%» is 110, as on a pocket calculator.
        private double _lastPercent = double.NaN;
        private double Percent(double left, double right)
        {
            if (double.IsNaN(_lastPercent)) return right;
            var p = _lastPercent;
            _lastPercent = double.NaN;
            return left * p;
        }

        private double Product()
        {
            var v = Power();
            while (true)
            {
                if (Eat('*')) { v *= Power(); _lastPercent = double.NaN; }
                else if (Eat('/'))
                {
                    var d = Power();
                    _lastPercent = double.NaN;
                    if (d == 0) throw new FormatException();
                    v /= d;
                }
                else return v;
            }
        }

        private double Power()
        {
            var b = Unary();
            if (!Eat('^')) return b;
            _lastPercent = double.NaN;
            return Math.Pow(b, Power()); // right-associative: 2^3^2 = 2^9
        }

        private double Unary()
        {
            if (Eat('-')) return -Unary();
            if (Eat('+')) return Unary();
            return Postfix();
        }

        private double Postfix()
        {
            var v = Atom();
            _lastPercent = double.NaN;
            if (Eat('%')) { _lastPercent = v / 100; return v / 100; }
            return v;
        }

        private double Atom()
        {
            if (Eat('('))
            {
                if (++_depth > 32) throw new FormatException();
                var v = Sum();
                _depth--;
                if (!Eat(')')) throw new FormatException();
                return v;
            }
            Skip();
            var start = _i;
            while (_i < s.Length && (char.IsDigit(s[_i]) || s[_i] is '.' or ',')) _i++;
            if (_i == start) throw new FormatException();
            var number = s[start.._i].Replace(',', '.');
            return double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : throw new FormatException();
        }
    }
}
