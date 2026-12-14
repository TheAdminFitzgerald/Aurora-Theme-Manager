using System;
using System.Collections.Generic;

namespace AuroraThemeManager
{
    /// <summary>
    /// Compares names as a person reads them: runs of digits by their value, the rest case-insensitively, so "2" comes
    /// before "10" and "medal 9" before "medal 10".
    /// </summary>
    internal sealed class NaturalOrder : IComparer<string>
    {
        internal static readonly NaturalOrder Instance = new NaturalOrder();

        public int Compare(string a, string b)
        {
            a = a ?? "";
            b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string x = a.Substring(si, i - si).TrimStart('0'), y = b.Substring(sj, j - sj).TrimStart('0');
                    if (x.Length != y.Length)
                        return x.Length.CompareTo(y.Length);
                    int c = string.CompareOrdinal(x, y);
                    if (c != 0)
                        return c;
                    continue;
                }
                int d = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                if (d != 0)
                    return d;
                i++;
                j++;
            }
            int left = (a.Length - i).CompareTo(b.Length - j);
            return left != 0 ? left : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
