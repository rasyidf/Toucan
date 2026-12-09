using Toucan.Core.Contracts;
using Toucan.Core.Services;
using Xunit;

namespace Toucan.Core.Tests;

/// <summary>The memory file holds the user's work across projects: a damaged or unreadable one is never replaced by an empty one.</summary>
public sealed class TranslationMemoryServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("toucan-tm-").FullName;

    private string MemoryFile => Path.Combine(_folder, "translation-memory.json");

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); }
        catch (IOException) { }
    }

    private static TranslationMemoryEntry Entry(string source = "Hello", string target = "Bonjour") => new(source, target, "en", "fr", DateTime.UtcNow);

    private string[] SetAside() => Directory.GetFiles(_folder, "translation-memory.json.corrupt-*");

    [Fact]
    public void EntriesSurviveARestart()
    {
        new TranslationMemoryService(MemoryFile).AddRange([Entry()]);

        var reopened = new TranslationMemoryService(MemoryFile);

        Assert.Equal(1, reopened.Count);
        Assert.Equal("Bonjour", reopened.Search("Hello", "en", "fr").Single().TargetText);
    }

    [Theory]
    [InlineData("[{\"SourceText\":\"Hello\",\"Targ")] // cut short, as a crash during a save used to leave it
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    public void ADamagedFileIsSetAsideNotOverwritten(string damaged)
    {
        File.WriteAllText(MemoryFile, damaged);
        var memory = new TranslationMemoryService(MemoryFile);

        memory.AddRange([Entry()]);

        Assert.Equal(damaged, File.ReadAllText(Assert.Single(SetAside())));
        Assert.Equal(1, new TranslationMemoryService(MemoryFile).Count);
    }

    [Fact]
    public void AnEntryWithMissingFieldsIsLeftOutAndTheRestAreKept()
    {
        File.WriteAllText(MemoryFile, """[{"SourceText":"Hello","TargetText":"Bonjour","SourceLanguage":"en","TargetLanguage":"fr","Timestamp":"2026-01-01T00:00:00Z"},{"SourceText":"Broken"},null]""");

        var memory = new TranslationMemoryService(MemoryFile);

        Assert.Equal(1, memory.Count);
        Assert.Empty(SetAside());
    }

    [Fact]
    public void AFileThatCannotBeReadIsNotSavedOver()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.UserName == "root", "Needs file modes that deny the current user.");
        new TranslationMemoryService(MemoryFile).AddRange([Entry()]);
        var before = File.ReadAllBytes(MemoryFile);
        File.SetUnixFileMode(MemoryFile, UnixFileMode.None);
        try
        {
            var memory = new TranslationMemoryService(MemoryFile);
            memory.AddRange([Entry("Goodbye", "Au revoir")]);
        }
        finally
        {
            File.SetUnixFileMode(MemoryFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Assert.Equal(before, File.ReadAllBytes(MemoryFile));
        Assert.Empty(SetAside());
    }

    [Fact]
    public void AFailedSaveDoesNotThrowAndKeepsTheEntriesForTheNextOne()
    {
        var blocked = Path.Combine(_folder, "not-a-folder");
        File.WriteAllText(blocked, "a file where the folder should be");
        var path = Path.Combine(blocked, "translation-memory.json");
        var memory = new TranslationMemoryService(path);

        memory.AddRange([Entry()]);
        Assert.Equal(1, memory.Count);

        File.Delete(blocked);
        memory.Save();
        Assert.Equal(1, new TranslationMemoryService(path).Count);
    }

    [Fact]
    public void TheCountIsRightBeforeAnythingElseHasReadTheFile()
    {
        new TranslationMemoryService(MemoryFile).AddRange([Entry()]);

        Assert.Equal(1, new TranslationMemoryService(MemoryFile).Count);
    }

    [Fact]
    public void ClearingEmptiesTheFileEvenWhenItWasNeverRead()
    {
        new TranslationMemoryService(MemoryFile).AddRange([Entry()]);

        new TranslationMemoryService(MemoryFile).Clear();

        Assert.Equal(0, new TranslationMemoryService(MemoryFile).Count);
        Assert.Empty(SetAside());
    }
}
