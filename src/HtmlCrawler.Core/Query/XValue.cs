using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Query
{
    public enum XValueKind
    {
        Number,
        String,
        Boolean,
        NodeSet,
    }

    /// <summary>Value produced while evaluating a predicate expression.</summary>
    public sealed class XValue
    {
        private XValue(XValueKind kind)
        {
            Kind = kind;
        }

        public XValueKind Kind { get; }

        public double Number { get; private set; }

        public string String { get; private set; }

        public bool Boolean { get; private set; }

        /// <summary>String values of the nodes in a node-set.</summary>
        public MyList<string> Set { get; private set; }

        public static XValue FromNumber(double n) => new XValue(XValueKind.Number) { Number = n };

        public static XValue FromString(string s) => new XValue(XValueKind.String) { String = s };

        public static XValue FromBool(bool b) => new XValue(XValueKind.Boolean) { Boolean = b };

        public static XValue FromSet(MyList<string> set) => new XValue(XValueKind.NodeSet) { Set = set };

        public bool ToBool()
        {
            switch (Kind)
            {
                case XValueKind.Boolean:
                    return Boolean;
                case XValueKind.Number:
                    return Number != 0 && !double.IsNaN(Number);
                case XValueKind.String:
                    return String.Length > 0;
                default:
                    return Set.Count > 0;
            }
        }

        public double ToNumber()
        {
            switch (Kind)
            {
                case XValueKind.Number:
                    return Number;
                case XValueKind.Boolean:
                    return Boolean ? 1 : 0;
                default:
                    return Numbers.Parse(ToStr());
            }
        }

        public string ToStr()
        {
            switch (Kind)
            {
                case XValueKind.String:
                    return String;
                case XValueKind.Number:
                    return Numbers.Format(Number);
                case XValueKind.Boolean:
                    return Boolean ? "true" : "false";
                default:
                    return Set.Count > 0 ? Set[0] : string.Empty;
            }
        }
    }

    /// <summary>Hand-written number parsing/formatting for XPath values.</summary>
    public static class Numbers
    {
        /// <summary>Parses "12", "-3.5", " 7 "; returns NaN for anything else.</summary>
        public static double Parse(string s)
        {
            s = Txt.Trim(s);
            if (s.Length == 0)
            {
                return double.NaN;
            }

            int i = 0;
            bool negative = false;
            if (s[0] == '-')
            {
                negative = true;
                i = 1;
            }

            double value = 0;
            bool digits = false;
            for (; i < s.Length && Txt.IsDigit(s[i]); i++)
            {
                value = value * 10 + (s[i] - '0');
                digits = true;
            }

            if (i < s.Length && s[i] == '.')
            {
                i++;
                double scale = 0.1;
                for (; i < s.Length && Txt.IsDigit(s[i]); i++)
                {
                    value += (s[i] - '0') * scale;
                    scale /= 10;
                    digits = true;
                }
            }

            if (!digits || i != s.Length)
            {
                return double.NaN;
            }

            return negative ? -value : value;
        }

        public static string Format(double n)
        {
            if (double.IsNaN(n))
            {
                return "NaN";
            }

            if (double.IsInfinity(n))
            {
                return n > 0 ? "Infinity" : "-Infinity";
            }

            var sb = new TextBuilder();
            if (n < 0)
            {
                sb.Append('-');
                n = -n;
            }

            // Round to 6 decimals, then print the integer part and the trimmed fraction.
            double scaled = System.Math.Round(n * 1000000);
            double whole = System.Math.Floor(scaled / 1000000);
            long micro = (long)(scaled - whole * 1000000);
            if (whole == 0)
            {
                sb.Append('0');
            }
            else
            {
                var digits = new MyList<char>();
                while (whole >= 1)
                {
                    double rest = System.Math.Floor(whole / 10);
                    digits.Add((char)('0' + (int)(whole - rest * 10)));
                    whole = rest;
                }

                for (int i = digits.Count - 1; i >= 0; i--)
                {
                    sb.Append(digits[i]);
                }
            }

            if (micro > 0)
            {
                var fractionDigits = new char[6];
                for (int i = 5; i >= 0; i--)
                {
                    fractionDigits[i] = (char)('0' + (int)(micro % 10));
                    micro /= 10;
                }

                int length = 6;
                while (fractionDigits[length - 1] == '0')
                {
                    length--;
                }

                sb.Append('.').Append(new string(fractionDigits, 0, length));
            }

            return sb.ToString();
        }
    }
}
