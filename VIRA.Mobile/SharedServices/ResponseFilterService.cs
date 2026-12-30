// ResponseFilterService.cs - filters assistant replies
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Service that inspects the AI‑generated response and removes or masks
/// content that should not be sent to the end‑user (e.g., internal debug data,
/// disallowed topics, or overly long answers). It mimics the "filter" step
/// used in Eagle GCS where multiple modules can veto a message before it
/// reaches the UI/Wearable.
/// </summary>
public class ResponseFilterService
{
    // Simple blacklist of words/phrases – can be extended via config file.
    private readonly HashSet<string> _blacklist = new(StringComparer.OrdinalIgnoreCase)
    {
        "debug", "stacktrace", "exception", "trace", "internal error"
    };

    // Optional whitelist – if a message contains a whitelisted keyword it
    // bypasses blacklist filtering (useful for technical commands).
    private readonly HashSet<string> _whitelist = new(StringComparer.OrdinalIgnoreCase)
    {
        "open app", "set alarm", "reminder"
    };

    // Regex to collapse multiple spaces and trim.
    private static readonly Regex _whitespace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>
    /// Returns a filtered version of <paramref name="rawMessage"/>. If the
    /// message is deemed unsafe, an empty string is returned so the caller can
    /// decide to drop the message.
    /// </summary>
    public string Filter(string rawMessage)
    {
        if (string.IsNullOrWhiteSpace(rawMessage))
            return string.Empty;

        // quick whitelist check – if any whitelisted token is present, skip blacklist.
        foreach (var w in _whitelist)
        {
            if (rawMessage.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
                return Normalize(rawMessage);
        }

        // blacklist scan – if any blacklisted term appears, drop the message.
        foreach (var b in _blacklist)
        {
            if (rawMessage.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0)
                return string.Empty;
        }

        return Normalize(rawMessage);
    }

    private static string Normalize(string message)
    {
        // collapse whitespace and trim edges
        var cleaned = _whitespace.Replace(message, " ");
        return cleaned.Trim();
    }
}
