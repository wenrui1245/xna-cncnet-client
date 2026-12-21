using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ClientCore.Accounts;

/// <summary>Local registration checks. The account service checks mail routing before sending.</summary>
public static class RegistrationEmail
{
    private static readonly Dictionary<string, string> Typos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gamail.com"] = "gmail.com",
        ["gmial.com"] = "gmail.com",
        ["gamil.com"] = "gmail.com",
        ["gmaill.com"] = "gmail.com",
        ["gmail.con"] = "gmail.com",
        ["gmail.cmo"] = "gmail.com",
        ["qq.con"] = "qq.com",
        ["qq.cmo"] = "qq.com",
        ["163.con"] = "163.com",
        ["126.con"] = "126.com",
        ["outlook.con"] = "outlook.com",
        ["outlok.com"] = "outlook.com",
        ["hotmail.con"] = "hotmail.com",
        ["hotmial.com"] = "hotmail.com"
    };

    public static bool TryParse(string input, out string address, out string suggestion)
    {
        address = null;
        suggestion = null;
        string value = input?.Trim() ?? string.Empty;
        int at = value.IndexOf('@');

        if (at < 1 || at > 64 || at != value.LastIndexOf('@') || at == value.Length - 1)
            return false;

        string local = value.Substring(0, at);

        if (local.StartsWith(".") || local.EndsWith(".") || local.Contains("..") ||
            !Regex.IsMatch(local, @"\A[a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+\z"))
            return false;

        string domain;

        try
        {
            domain = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(value.Substring(at + 1)).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (at + 1 + domain.Length > 254 || !domain.Contains(".") || domain.EndsWith(".") ||
            Regex.IsMatch(domain, @"\.[0-9]+\z"))
            return false;

        if (Typos.TryGetValue(domain, out suggestion))
            return false;

        address = local + "@" + domain;

        return true;
    }
}
