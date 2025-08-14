public class LoggingRedactionSettings
{
    /// <summary>
    /// List of sensitive key patterns to redact. Supports regular expressions.
    /// Example: ".*Password.*", "^Secret", "Key$", "Cvv"
    /// </summary>
    public List<string> SensitiveKeys { get; set; } = new();

    /// <summary>
    /// If true, redacted values will be replaced with [REDACTED:&lt;key&gt;].
    /// If false, they will be replaced with "***REDACTED***".
    /// </summary>
    public bool UseNamedRedaction { get; set; } = true;
}
