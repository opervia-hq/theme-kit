using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// Assets from a theme folder never come from outside <c>assets/</c> through a symbolic link (AGENTS.md §6.4), and the
/// file checked is the file opened and read, so a link swapped in after a check can't change what is read.
/// </summary>
public class AssetLinkTests
{
    [TestCase("the file", "secret.css")]
    [TestCase("a folder on the way", "linked/secret.css")]
    [TestCase("the assets folder", "secret.css")]
    public void An_asset_that_is_or_goes_through_a_symbolic_link_is_not_found(string linked, string assetPath)
    {
        using var outside = new TempTheme();
        outside.With("secret.css", "SECRET");
        using var harness = new RenderHarness();
        var assets = Path.Combine(harness.Theme.Root, "assets");

        switch (linked)
        {
            case "the file":
                harness.Theme.With("assets/theme.css", "a{}");
                SymbolicLink(() => File.CreateSymbolicLink(Path.Combine(assets, "secret.css"), Path.Combine(outside.Root, "secret.css")));
                break;
            case "a folder on the way":
                harness.Theme.With("assets/theme.css", "a{}");
                SymbolicLink(() => Directory.CreateSymbolicLink(Path.Combine(assets, "linked"), outside.Root));
                break;
            default:
                SymbolicLink(() => Directory.CreateSymbolicLink(assets, outside.Root));
                break;
        }

        Assert.That(File.ReadAllText(Path.Combine([assets, .. assetPath.Split('/')])), Is.EqualTo("SECRET"), "the link must work");
        Assert.That(ThemeCheck.Run(harness.Theme.Root).FindAsset(assetPath), Is.Null);
    }

    [Test]
    public void A_file_opened_through_a_symbolic_link_fails_the_check_of_the_opened_file()
    {
        // What a link swapped in between the path checks and the open would give: the opened file is checked, not the path.
        using var outside = new TempTheme();
        outside.With("secret.css", "SECRET");
        using var harness = new RenderHarness();
        harness.Theme.With("assets/theme.css", "a{}");
        var assets = Path.Combine(harness.Theme.Root, "assets");
        SymbolicLink(() => Directory.CreateSymbolicLink(Path.Combine(assets, "linked"), outside.Root));

        using var real = File.OpenHandle(Path.Combine(assets, "theme.css"));
        using var throughLink = File.OpenHandle(Path.Combine(assets, "linked", "secret.css"));

        Assert.That(ThemeAssets.IsAssetFile(real, harness.Theme.Root, ["theme.css"]), Is.True);
        Assert.That(ThemeAssets.IsAssetFile(throughLink, harness.Theme.Root, ["linked", "secret.css"]), Is.False);
    }

    [Test]
    public void A_file_opened_through_a_junction_fails_the_check_of_the_opened_file()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Junctions are Windows only.");
        }

        // A junction needs no special rights, so this runs on every Windows machine, unlike the symbolic link tests.
        using var outside = new TempTheme();
        outside.With("secret.css", "SECRET");
        using var harness = new RenderHarness();
        harness.Theme.With("assets/theme.css", "a{}");
        var link = Path.Combine(harness.Theme.Root, "assets", "linked");
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, outside.Root])
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var mklink = System.Diagnostics.Process.Start(start)!)
        {
            mklink.WaitForExit();
            Assert.That(mklink.ExitCode, Is.Zero, "creating the junction");
        }

        using var throughLink = File.OpenHandle(Path.Combine(link, "secret.css"));

        Assert.That(ThemeAssets.IsAssetFile(throughLink, harness.Theme.Root, ["linked", "secret.css"]), Is.False);
        Assert.That(ThemeCheck.Run(harness.Theme.Root).FindAsset("linked/secret.css"), Is.Null);
    }

    private static void SymbolicLink(Action create)
    {
        try
        {
            create();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Ignore($"This machine can't create symbolic links: {ex.Message}");
        }
    }
}
