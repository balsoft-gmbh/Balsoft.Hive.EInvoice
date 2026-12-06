using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Balsoft.Hive.EInvoice;

/// <summary>
/// Check digits of VAT identifiers as the national tax offices define them (the algorithms the EU VIES service and
/// python-stdnum use). Countries without an algorithm here are not judged.
/// </summary>
public static class VatIdentifier
{
    private static readonly Dictionary<string, Func<string, bool>> Checks = new(StringComparer.Ordinal)
    {
        ["DE"] = De, ["AT"] = At, ["BE"] = Be, ["NL"] = Nl, ["FR"] = Fr, ["IT"] = It,
        ["LU"] = Lu, ["DK"] = Dk, ["PL"] = Pl, ["CH"] = Ch,
    };

    /// <summary>The identifier upper case without spaces, dots and hyphens.</summary>
    public static string Compact(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
            if (!char.IsWhiteSpace(c) && c != '.' && c != '-') sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    /// <summary>
    /// True when the check digits of <paramref name="value"/> are right, false when they or the country's format are
    /// wrong, null when the country has no algorithm here.
    /// </summary>
    public static bool? HasValidCheckDigits(string? value)
    {
        if (value is null) return null;
        string vat = Compact(value);
        if (vat.Length < 3 || !Checks.TryGetValue(vat.Substring(0, 2), out var check)) return null;
        return check(vat.Substring(2));
    }

    private static int D(char c) => c - '0';

    private static bool Digits(string s, int length) => s.Length == length && s.All(char.IsDigit);

    // ISO 7064 MOD 11,10
    private static bool De(string n)
    {
        if (!Digits(n, 9) || n[0] == '0') return false;
        int p = 10;
        for (int i = 0; i < 8; i++)
        {
            int s = (D(n[i]) + p) % 10;
            if (s == 0) s = 10;
            p = 2 * s % 11;
        }
        return (11 - p) % 10 == D(n[8]);
    }

    private static bool At(string n)
    {
        if (n.Length != 9 || n[0] != 'U' || !Digits(n.Substring(1), 8)) return false;
        int sum = 0;
        for (int i = 0; i < 7; i++)
        {
            int x = D(n[i + 1]) * (i % 2 == 1 ? 2 : 1);
            sum += x / 10 + x % 10;
        }
        return (10 - (sum + 4) % 10) % 10 == D(n[8]);
    }

    private static bool Be(string n)
    {
        if (n.Length == 9) n = "0" + n;
        if (!Digits(n, 10) || n[0] > '1') return false;
        return 97 - long.Parse(n.Substring(0, 8)) % 97 == int.Parse(n.Substring(8));
    }

    // Before 2020 a weighted mod 11 over the RSIN; since then also ISO 7064 MOD 97-10 over "NL" and the number.
    private static bool Nl(string n)
    {
        if (n.Length != 12 || n[9] != 'B' || !Digits(n.Substring(0, 9), 9) || !Digits(n.Substring(10), 2)) return false;
        int sum = 0;
        for (int i = 0; i < 8; i++) sum += D(n[i]) * (9 - i);
        sum %= 11;
        if (sum != 10 && sum == D(n[8])) return true;
        return Mod97("NL" + n) == 1;
    }

    private static bool Fr(string n)
    {
        if (n.Length != 11 || !Digits(n.Substring(2), 9)) return false;
        if (!char.IsDigit(n[0]) || !char.IsDigit(n[1]))
            return char.IsLetterOrDigit(n[0]) && char.IsLetterOrDigit(n[1]) && n[0] is not ('I' or 'O') && n[1] is not ('I' or 'O');
        return int.Parse(n.Substring(0, 2)) == (12 + 3 * (long.Parse(n.Substring(2)) % 97)) % 97;
    }

    // Luhn
    private static bool It(string n)
    {
        if (!Digits(n, 11)) return false;
        int sum = 0;
        for (int i = 0; i < 11; i++)
        {
            int d = D(n[10 - i]);
            if (i % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
            sum += d;
        }
        return sum % 10 == 0;
    }

    private static bool Lu(string n) => Digits(n, 8) && int.Parse(n.Substring(0, 6)) % 89 == int.Parse(n.Substring(6));

    private static bool Dk(string n)
    {
        if (!Digits(n, 8) || n[0] == '0') return false;
        int[] w = { 2, 7, 6, 5, 4, 3, 2, 1 };
        return n.Select((c, i) => D(c) * w[i]).Sum() % 11 == 0;
    }

    private static bool Pl(string n)
    {
        if (!Digits(n, 10)) return false;
        int[] w = { 6, 5, 7, 2, 3, 4, 5, 6, 7 };
        int sum = n.Take(9).Select((c, i) => D(c) * w[i]).Sum() % 11;
        return sum != 10 && sum == D(n[9]);
    }

    // Swiss UID "CHE" + 9 digits, optionally followed by MWST, TVA or IVA.
    private static bool Ch(string n)
    {
        var m = Regex.Match(n, @"^E(\d{9})(MWST|TVA|IVA)?$", RegexOptions.CultureInvariant);
        if (!m.Success) return false;
        string d = m.Groups[1].Value;
        int[] w = { 5, 4, 3, 2, 7, 6, 5, 4 };
        int check = 11 - d.Take(8).Select((c, i) => D(c) * w[i]).Sum() % 11;
        if (check == 11) check = 0;
        return check != 10 && check == D(d[8]);
    }

    /// <summary>ISO 7064 MOD 97-10 remainder, letters counted as 10 to 35.</summary>
    internal static int Mod97(string value)
    {
        int remainder = 0;
        foreach (char c in value)
        {
            int digit;
            if (c >= '0' && c <= '9') digit = c - '0';
            else if (c >= 'A' && c <= 'Z') digit = c - 'A' + 10;
            else return -1;
            remainder = digit >= 10 ? (remainder * 100 + digit) % 97 : (remainder * 10 + digit) % 97;
        }
        return remainder;
    }
}
