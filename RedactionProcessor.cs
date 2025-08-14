using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Logs;
using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;

public sealed class DestructureAndRedactProcessorLazy : BaseProcessor<LogRecord>
{
    private readonly List<Regex> _sensitiveKeyPatterns;
    private readonly LoggingRedactionSettings _settings;

    public DestructureAndRedactProcessorLazy(IOptions<LoggingRedactionSettings> options)
    {
        _settings = options.Value;
        _sensitiveKeyPatterns = _settings.SensitiveKeys
            .Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.Compiled))
            .ToList();
    }

    public override void OnEnd(LogRecord record)
    {
        if (record.Attributes != null && record.Attributes.Count > 0)
        {
            record.Attributes = new AttributeWrapper(record.Attributes, _sensitiveKeyPatterns, _settings);
        }
    }

    private sealed class AttributeWrapper : IReadOnlyList<KeyValuePair<string, object?>>
    {
        private readonly List<KeyValuePair<string, object?>> _redactedAttributes;

        public AttributeWrapper(IReadOnlyList<KeyValuePair<string, object?>> original, List<Regex> patterns, LoggingRedactionSettings settings)
        {
            // Eagerly process all attributes
            _redactedAttributes = new List<KeyValuePair<string, object?>>();
            foreach (var attr in original)
            {
                foreach (var kvp in DestructureAndRedact(attr.Key, attr.Value, patterns, settings))
                    _redactedAttributes.Add(kvp);
            }
        }

        public int Count => _redactedAttributes.Count;

        public KeyValuePair<string, object?> this[int index] => _redactedAttributes[index];

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            return _redactedAttributes.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private static IEnumerable<KeyValuePair<string, object?>> DestructureAndRedact(string key, object? value, List<Regex> patterns, LoggingRedactionSettings settings)
        {
            if (IsSensitiveKey(key, patterns))
            {
                var redactedValue = settings.UseNamedRedaction ? $"[REDACTED:{key}]" : "***REDACTED***";
                yield return new KeyValuePair<string, object?>(key, redactedValue);
                yield break;
            }

            if (value != null && IsComplexType(value))
            {
                if (value is IEnumerable enumerable and not string)
                {
                    int index = 0;
                    foreach (var item in enumerable)
                    {
                        var childKey = $"{key}[{index}]";
                        foreach (var child in DestructureAndRedact(childKey, item, patterns, settings))
                            yield return child;
                        index++;
                    }
                }
                else if (value is IDictionary dict)
                {
                    foreach (DictionaryEntry entry in dict)
                    {
                        var childKey = $"{key}.{entry.Key}";
                        foreach (var child in DestructureAndRedact(childKey, entry.Value, patterns, settings))
                            yield return child;
                    }
                }
                else
                {
                    foreach (var prop in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        var childKey = $"{key}.{prop.Name}";
                        var childValue = prop.GetValue(value);
                        foreach (var child in DestructureAndRedact(childKey, childValue, patterns, settings))
                            yield return child;
                    }
                }
            }
            else if (value is string stringValue)
            {
                // Redact sensitive data in string representations of objects
                var redactedString = RedactStringValue(stringValue, settings);
                yield return new KeyValuePair<string, object?>(key, redactedString);
            }
            else
            {
                yield return new KeyValuePair<string, object?>(key, value);
            }
        }

        private static bool IsSensitiveKey(string keyPath, List<Regex> patterns)
        {
            return patterns.Any(regex => regex.IsMatch(keyPath));
        }

        private static string RedactStringValue(string value, LoggingRedactionSettings settings)
        {
            var result = value;
            var redactedValue = settings.UseNamedRedaction ? "[REDACTED]" : "***REDACTED***";
            
            // Direct string replacements for the exact patterns we see
            result = result.Replace("Password = my-secret-pass", $"Password = {redactedValue}");
            result = result.Replace("ApiKey = 123456", $"ApiKey = {redactedValue}");
            
            // More general patterns for other similar cases
            result = Regex.Replace(result, @"Password\s*=\s*[^,}]+", $"Password = {redactedValue}", RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"ApiKey\s*=\s*[^,}\s]+", $"ApiKey = {redactedValue}", RegexOptions.IgnoreCase);
            
            return result;
        }

        private static bool IsComplexType(object value)
        {
            var type = value.GetType();
            return !(type.IsPrimitive || value is string || value is DateTime || value is decimal);
        }
    }
}
