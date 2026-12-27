using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

/// <summary>
/// Turns Topsy Turvy and UtopIR names into valid .NET namespace and class names.
/// </summary>
/// <remarks>
/// UtopIR itself has no notion of a class, so the rules for what a name becomes on the .NET side live here
/// with the emitter rather than in UtopIR.
/// </remarks>
public static class CilNaming
{
    /// <summary>
    /// Determines whether a value is a valid dot-separated .NET namespace, such as <c>Mikado.Titipu</c>.
    /// </summary>
    /// <param name="value">The candidate namespace.</param>
    /// <returns><c>true</c> when every segment is a valid identifier, otherwise <c>false</c>.</returns>
    public static bool IsValidNamespace(string value) =>
        value.Length > 0 && value.Split('.').All(IsValidIdentifier);

    /// <summary>
    /// Converts a file name or other free text into a Pascal Case class name.
    /// </summary>
    /// <param name="value">The text to convert, such as <c>my-helper_file</c>.</param>
    /// <returns>The Pascal Case identifier, such as <c>MyHelperFile</c>.</returns>
    public static string ToPascalCase(string value)
    {
        StringBuilder builder = new();
        bool startOfWord = true;
        foreach (char character in value)
        {
            if (!char.IsLetterOrDigit(character))
            {
                startOfWord = true;
                continue;
            }

            builder.Append(startOfWord ? char.ToUpperInvariant(character) : character);
            startOfWord = false;
        }

        return ToIdentifier(builder.ToString());
    }

    /// <summary>
    /// Converts free text into a valid .NET identifier by replacing invalid characters with underscores.
    /// </summary>
    /// <param name="value">The text to convert.</param>
    /// <returns>A valid identifier, never empty.</returns>
    public static string ToIdentifier(string value)
    {
        string cleaned = new([.. value.Select(character => char.IsLetterOrDigit(character) || character == '_' ? character : '_')]);
        if (cleaned.Length == 0)
        {
            return "_";
        }

        return char.IsDigit(cleaned[0]) ? "_" + cleaned : cleaned;
    }

    /// <summary>
    /// Converts free text into a valid dot-separated namespace by converting each segment with <see cref="ToIdentifier"/>.
    /// </summary>
    /// <param name="value">The text to convert, such as an assembly name.</param>
    /// <returns>A valid namespace.</returns>
    public static string ToNamespace(string value) =>
        string.Join('.', value.Split('.', StringSplitOptions.RemoveEmptyEntries).Select(ToIdentifier));

    /// <summary>
    /// Joins namespace parts with dots, skipping empty parts.
    /// </summary>
    /// <param name="parts">The parts to join.</param>
    /// <returns>The joined namespace, which is empty when every part is empty.</returns>
    public static string JoinNamespace(IEnumerable<string> parts) =>
        string.Join('.', parts.Where(part => part.Length > 0));

    /// <summary>
    /// Determines whether a value is a valid .NET identifier made of letters, digits and underscores that does not start with a digit.
    /// </summary>
    /// <param name="value">The candidate identifier.</param>
    /// <returns><c>true</c> when the value is a valid identifier, otherwise <c>false</c>.</returns>
    private static bool IsValidIdentifier(string value) =>
        value.Length > 0
        && (char.IsLetter(value[0]) || value[0] == '_')
        && value.All(character => char.IsLetterOrDigit(character) || character == '_');
}
