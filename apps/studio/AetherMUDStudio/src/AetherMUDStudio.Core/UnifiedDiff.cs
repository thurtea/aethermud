namespace AetherMUDStudio.Core;

public static class UnifiedDiff
{
    public static string Create(string original, string generated, string originalName, string generatedName)
    {
        var before = Lines(original);
        var after = Lines(generated);
        var output = new List<string> { $"--- {originalName}", $"+++ {generatedName}" };
        var max = Math.Max(before.Length, after.Length);
        for (var index = 0; index < max; index++)
        {
            var left = index < before.Length ? before[index] : null;
            var right = index < after.Length ? after[index] : null;
            if (left == right) continue;
            if (left is not null) output.Add("-" + left);
            if (right is not null) output.Add("+" + right);
        }
        return output.Count == 2 ? "No changes.\n" : string.Join('\n', output) + '\n';
    }

    static string[] Lines(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
}
