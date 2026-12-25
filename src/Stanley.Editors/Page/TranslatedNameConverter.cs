using System.Globalization;
using Avalonia.Data.Converters;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Shows a name from a table kept in English (a layout preset's, a skin tone's - docs/localisation.md §3) in the
/// UI's language, for a binding straight to the table's item: <c>{Binding Name, Converter={x:Static local:TranslatedNameConverter.Instance}}</c>.
/// A name with no translation - one the user typed - comes through as it is.
/// </summary>
public sealed class TranslatedNameConverter : IValueConverter
{
    public static TranslatedNameConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is string name ? T(name) : value;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
