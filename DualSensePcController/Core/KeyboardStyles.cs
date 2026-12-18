namespace DualSensePcController.Core;

public static class KeyboardStyles
{
    public const string Dark = "dark";
    public const string Light = "light";
    public const string Plain = "plain";

    public static string Normalize(string? style) => style switch
    {
        "light" or "Light" => Light,
        "plain" or "Plain" => Plain,
        _ => Dark
    };
}

public static class FieldRules
{
    public static bool IsEditableName(string? programmaticName)
    {
        if (string.IsNullOrEmpty(programmaticName))
            return false;
        return programmaticName.EndsWith(".Edit", StringComparison.Ordinal)
            || programmaticName.EndsWith(".Document", StringComparison.Ordinal)
            || programmaticName.EndsWith(".Spinner", StringComparison.Ordinal);
    }
}
