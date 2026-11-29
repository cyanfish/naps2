namespace NAPS2.Platform;

public interface IOpenWith
{
    public IEnumerable<OpenWithEntry> GetEntries(string fileExt);
    public void OpenWith(string entryId, IEnumerable<string> filePaths);
    public IMemoryImage? LoadIcon(OpenWithEntry entry);
    public bool UsesSystemPicker => false;
    public Task<bool> OpenWithSystemPicker(string filePath) => throw new NotSupportedException();
}

public record OpenWithEntry(string Id, string Name, string IconPath, int IconIndex);