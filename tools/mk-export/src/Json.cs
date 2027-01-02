using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MK.Core;

namespace MK.Tools.Export;

/// <summary>
/// Thin wrapper over <see cref="Utf8JsonWriter"/>: compact UTF-8 JSON with readable Cyrillic, fixed-point numbers
/// written from their decimal string form (no floating point anywhere on the way to the file).
/// </summary>
public sealed class Json : IDisposable
{
    private readonly MemoryStream _stream = new();
    private readonly Utf8JsonWriter _w;

    /// <summary>Creates an empty writer.</summary>
    public Json()
    {
        _w = new Utf8JsonWriter(_stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Indented = false });
    }

    /// <summary>The underlying writer.</summary>
    public Utf8JsonWriter W => _w;

    /// <summary>Starts an object (optionally as a property).</summary>
    public void Obj(string? name = null)
    {
        if (name == null)
        {
            _w.WriteStartObject();
        }
        else
        {
            _w.WriteStartObject(name);
        }
    }

    /// <summary>Ends an object.</summary>
    public void End() => _w.WriteEndObject();

    /// <summary>Starts an array (optionally as a property).</summary>
    public void Arr(string? name = null)
    {
        if (name == null)
        {
            _w.WriteStartArray();
        }
        else
        {
            _w.WriteStartArray(name);
        }
    }

    /// <summary>Ends an array.</summary>
    public void EndArr() => _w.WriteEndArray();

    /// <summary>String property; null is written as JSON null.</summary>
    public void Str(string name, string? value)
    {
        if (value == null)
        {
            _w.WriteNull(name);
        }
        else
        {
            _w.WriteString(name, value);
        }
    }

    /// <summary>String array element; null is written as JSON null.</summary>
    public void Str(string? value)
    {
        if (value == null)
        {
            _w.WriteNullValue();
        }
        else
        {
            _w.WriteStringValue(value);
        }
    }

    /// <summary>Integer property.</summary>
    public void Int(string name, long value) => _w.WriteNumber(name, value);

    /// <summary>Integer array element.</summary>
    public void Int(long value) => _w.WriteNumberValue(value);

    /// <summary>Boolean property.</summary>
    public void Bool(string name, bool value) => _w.WriteBoolean(name, value);

    /// <summary>Null property.</summary>
    public void Null(string name) => _w.WriteNull(name);

    /// <summary>Null array element.</summary>
    public void Null() => _w.WriteNullValue();

    /// <summary>Fixed-point property with <paramref name="decimals"/> digits.</summary>
    public void Num(string name, Fx value, int decimals = 2)
    {
        _w.WritePropertyName(name);
        _w.WriteRawValue(Trim(value.ToString(decimals)), skipInputValidation: true);
    }

    /// <summary>Fixed-point array element with <paramref name="decimals"/> digits.</summary>
    public void Num(Fx value, int decimals = 2) => _w.WriteRawValue(Trim(value.ToString(decimals)), skipInputValidation: true);

    /// <summary>Finished document as a UTF-8 string with a trailing newline.</summary>
    public string Finish()
    {
        _w.Flush();
        return Encoding.UTF8.GetString(_stream.ToArray()) + "\n";
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _w.Dispose();
        _stream.Dispose();
    }

    /// <summary>Drops trailing zeros of a decimal string ("12.50" → "12.5", "3.00" → "3", "-0.00" → "0").</summary>
    public static string Trim(string s)
    {
        if (s.IndexOf('.', StringComparison.Ordinal) >= 0)
        {
            s = s.TrimEnd('0').TrimEnd('.');
        }

        return s == "-0" || s.Length == 0 ? "0" : s;
    }

    /// <summary>Invariant integer text.</summary>
    public static string Inv(long v) => v.ToString(CultureInfo.InvariantCulture);
}
