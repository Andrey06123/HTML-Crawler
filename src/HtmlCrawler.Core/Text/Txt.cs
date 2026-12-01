using System;
using HtmlCrawler.Core.Collections;

namespace HtmlCrawler.Core.Text
{
    /// <summary>
    /// Hand-written string helpers. The assignment forbids string.Split, IndexOf, Regex, LINQ etc.,
    /// so every text operation the project needs lives here.
    /// </summary>
    public static class Txt
    {
        public static bool IsWhitespace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';

        public static bool IsLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

        public static bool IsDigit(char c) => c >= '0' && c <= '9';

        public static char ToLower(char c) => c >= 'A' && c <= 'Z' ? (char)(c + 32) : c;

        public static string ToLower(string s)
        {
            if (s == null)
            {
                return null;
            }

            var chars = new char[s.Length];
            for (int i = 0; i < s.Length; i++)
            {
                chars[i] = ToLower(s[i]);
            }

            return new string(chars);
        }

        public static bool AreEqual(string a, string b)
        {
            if (ReferenceEquals(a, b))
            {
                return true;
            }

            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        public static bool EqualsIgnoreCase(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return a == null && b == null;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (ToLower(a[i]) != ToLower(b[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public static string Sub(string s, int start, int length)
        {
            if (start < 0 || length < 0 || start + length > s.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(start));
            }

            var chars = new char[length];
            for (int i = 0; i < length; i++)
            {
                chars[i] = s[start + i];
            }

            return new string(chars);
        }

        public static string Sub(string s, int start) => Sub(s, start, s.Length - start);

        /// <summary>True when <paramref name="s"/> contains <paramref name="part"/> at position <paramref name="pos"/>.</summary>
        public static bool MatchAt(string s, int pos, string part, bool ignoreCase = false)
        {
            if (pos < 0 || pos + part.Length > s.Length)
            {
                return false;
            }

            for (int i = 0; i < part.Length; i++)
            {
                char a = s[pos + i];
                char b = part[i];
                if (ignoreCase)
                {
                    a = ToLower(a);
                    b = ToLower(b);
                }

                if (a != b)
                {
                    return false;
                }
            }

            return true;
        }

        public static bool StartsWith(string s, string prefix, bool ignoreCase = false) => MatchAt(s, 0, prefix, ignoreCase);

        public static bool EndsWith(string s, string suffix, bool ignoreCase = false) =>
            s.Length >= suffix.Length && MatchAt(s, s.Length - suffix.Length, suffix, ignoreCase);

        /// <summary>Finds <paramref name="part"/> in <paramref name="s"/> starting from <paramref name="from"/>; -1 when missing.</summary>
        public static int Find(string s, string part, int from = 0, bool ignoreCase = false)
        {
            for (int i = from; i <= s.Length - part.Length; i++)
            {
                if (MatchAt(s, i, part, ignoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        public static int Find(string s, char c, int from = 0)
        {
            for (int i = from; i < s.Length; i++)
            {
                if (s[i] == c)
                {
                    return i;
                }
            }

            return -1;
        }

        public static int FindLast(string s, char c)
        {
            for (int i = s.Length - 1; i >= 0; i--)
            {
                if (s[i] == c)
                {
                    return i;
                }
            }

            return -1;
        }

        public static string Trim(string s)
        {
            int start = 0;
            int end = s.Length - 1;
            while (start <= end && IsWhitespace(s[start]))
            {
                start++;
            }

            while (end >= start && IsWhitespace(s[end]))
            {
                end--;
            }

            return start == 0 && end == s.Length - 1 ? s : Sub(s, start, end - start + 1);
        }

        public static bool IsBlank(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (!IsWhitespace(s[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Trims the text and collapses every run of whitespace to a single space (HTML text semantics).</summary>
        public static string CollapseWhitespace(string s)
        {
            var sb = new TextBuilder(s.Length);
            bool pendingSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                if (IsWhitespace(s[i]))
                {
                    pendingSpace = sb.Length > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }

                sb.Append(s[i]);
            }

            return sb.ToString();
        }

        public static string Concat(string a, string b)
        {
            var sb = new TextBuilder(a.Length + b.Length);
            return sb.Append(a).Append(b).ToString();
        }

        public static string FromInt(int value)
        {
            if (value == 0)
            {
                return "0";
            }

            bool negative = value < 0;
            long v = value;
            if (negative)
            {
                v = -v;
            }

            var digits = new char[12];
            int pos = digits.Length;
            while (v > 0)
            {
                digits[--pos] = (char)('0' + (int)(v % 10));
                v /= 10;
            }

            if (negative)
            {
                digits[--pos] = '-';
            }

            return new string(digits, pos, digits.Length - pos);
        }

        public static bool TryParseInt(string s, out int value)
        {
            value = 0;
            s = Trim(s);
            if (s.Length == 0)
            {
                return false;
            }

            int i = 0;
            bool negative = false;
            if (s[0] == '-' || s[0] == '+')
            {
                negative = s[0] == '-';
                i = 1;
                if (s.Length == 1)
                {
                    return false;
                }
            }

            long result = 0;
            for (; i < s.Length; i++)
            {
                if (!IsDigit(s[i]))
                {
                    return false;
                }

                result = result * 10 + (s[i] - '0');
                if (result > int.MaxValue)
                {
                    return false;
                }
            }

            value = (int)(negative ? -result : result);
            return true;
        }

        /// <summary>Splits on a separator character (own replacement of string.Split).</summary>
        public static MyList<string> SplitOn(string s, char separator)
        {
            var parts = new MyList<string>();
            int start = 0;
            for (int i = 0; i <= s.Length; i++)
            {
                if (i == s.Length || s[i] == separator)
                {
                    parts.Add(Sub(s, start, i - start));
                    start = i + 1;
                }
            }

            return parts;
        }

        public static string Join(MyList<string> parts, string separator)
        {
            var sb = new TextBuilder();
            for (int i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(separator);
                }

                sb.Append(parts[i]);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Splits a command line into arguments. Double-quoted segments form one argument
        /// (single quotes inside them are kept, so XPath predicates like [@id='p3'] survive).
        /// A backslash escapes a double quote inside a quoted argument.
        /// </summary>
        public static MyList<string> SplitCommandLine(string line)
        {
            var args = new MyList<string>();
            var current = new TextBuilder();
            bool inQuotes = false;
            bool hasToken = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '\\' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else if (c == '"')
                    {
                        inQuotes = false;
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
                else if (c == '"')
                {
                    inQuotes = true;
                    hasToken = true;
                }
                else if (IsWhitespace(c))
                {
                    if (hasToken)
                    {
                        args.Add(current.ToString());
                        current.Clear();
                        hasToken = false;
                    }
                }
                else
                {
                    current.Append(c);
                    hasToken = true;
                }
            }

            if (inQuotes)
            {
                throw new FormatException("Unterminated quoted argument.");
            }

            if (hasToken)
            {
                args.Add(current.ToString());
            }

            return args;
        }
    }
}
