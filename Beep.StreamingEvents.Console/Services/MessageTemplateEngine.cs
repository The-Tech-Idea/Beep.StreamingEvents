using System;
using System.Text.RegularExpressions;

namespace TheTechIdea.Beep.StreamandEvents.Console.Services;

/// <summary>
/// Resolves <c>{{token}}</c> placeholders in load-generator message templates.
/// Supported tokens: {{guid}}, {{seq}}, {{rand:N}}, {{now:format}}.
/// </summary>
public static class MessageTemplateEngine
{
    public static readonly string DefaultTemplate =
        """{"eventId":"{{guid}}","orderId":"ORD-{{seq}}","customerId":"CUST-{{rand:1000}}","amount":{{rand:10000}},"timestamp":"{{now:O}}"}""";

    public static string Resolve(string? template, int seq)
    {
        var t = string.IsNullOrEmpty(template) ? DefaultTemplate : template;
        t = t.Replace("{{guid}}", Guid.NewGuid().ToString());
        t = t.Replace("{{seq}}", seq.ToString());
        t = ResolveTokens(t, @"\{\{rand:(\d+)\}\}",
            m => Random.Shared.Next(0, int.Parse(m.Groups[1].Value)).ToString());
        t = ResolveTokens(t, @"\{\{now:([^}]+)\}\}",
            m => DateTime.UtcNow.ToString(m.Groups[1].Value));
        return t;
    }

    private static string ResolveTokens(string input, string pattern, MatchEvaluator evaluator) =>
        Regex.Replace(input, pattern, evaluator);
}
