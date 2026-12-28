using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.Core.IntegrationTests;

/// <summary>An avatar's files, as stored by a real provider.</summary>
public sealed class FileTests
{
    [Fact]
    public async Task AFileIsStoredByteForByteListedChangedAndDeleted()
    {
        using var rig = await LocalFileRig.StartAsync();
        var owner = Guid.NewGuid();
        var files = new FilesManager(rig.Store, rig.Dna);
        var bytes = Enumerable.Range(0, 70_000).Select(i => (byte)(i % 256)).ToArray();

        var uploaded = await files.UploadFileAsync(owner, "map.bin", bytes, "application/octet-stream");
        Assert.False(uploaded.IsError, uploaded.Message);
        Guid id = uploaded.Result.Id;

        var downloaded = await files.DownloadFileAsync(owner, id);
        Assert.False(downloaded.IsError, downloaded.Message);
        Assert.Equal(bytes, downloaded.Result.Data);
        Assert.Equal("map.bin", downloaded.Result.FileName);
        Assert.Equal("application/octet-stream", downloaded.Result.ContentType);

        var updated = await files.UpdateFileMetadataAsync(owner, id, new Dictionary<string, object> { ["label"] = "level one" });
        Assert.False(updated.IsError, updated.Message);
        var metadata = await files.GetFileMetadataAsync(owner, id);
        Assert.False(metadata.IsError, metadata.Message);
        Assert.Equal("level one", metadata.Result.Metadata["label"]?.ToString());
        Assert.Equal(bytes.Length, metadata.Result.Size);
        Assert.Equal(bytes, (await files.DownloadFileAsync(owner, id)).Result.Data);

        var listed = await files.GetAllFilesForAvatarAsync(owner);
        Assert.False(listed.IsError, listed.Message);
        Assert.Equal(id, Assert.Single(listed.Result).Id);
        Assert.Equal(1, (await files.GetFileCountForAvatarAsync(owner)).Result);

        var deleted = await files.DeleteFileAsync(owner, id);
        Assert.False(deleted.IsError, deleted.Message);
        Assert.True((await files.DownloadFileAsync(owner, id)).IsError);
        Assert.Empty((await files.GetAllFilesForAvatarAsync(owner)).Result);
    }

    [Fact]
    public async Task AnotherAvatarSeesNothingOfAFileAndCannotChangeIt()
    {
        using var rig = await LocalFileRig.StartAsync();
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var files = new FilesManager(rig.Store, rig.Dna);
        Guid id = (await files.UploadFileAsync(owner, "note.txt", new byte[] { 1, 2, 3 }, "text/plain")).Result.Id;

        Assert.True((await files.DownloadFileAsync(other, id)).IsError);
        Assert.True((await files.GetFileMetadataAsync(other, id)).IsError);
        Assert.True((await files.UpdateFileMetadataAsync(other, id, new Dictionary<string, object>())).IsError);
        Assert.True((await files.DeleteFileAsync(other, id)).IsError);
        Assert.Empty((await files.GetAllFilesForAvatarAsync(other)).Result);
        Assert.False((await files.DownloadFileAsync(owner, id)).IsError);
    }

    [Fact]
    public async Task MissingDataIsRefused()
    {
        using var rig = await LocalFileRig.StartAsync();
        var files = new FilesManager(rig.Store, rig.Dna);

        Assert.True((await files.UploadFileAsync(Guid.NewGuid(), "x", null!, "text/plain")).IsError);
        Assert.True((await files.UpdateFileMetadataAsync(Guid.NewGuid(), Guid.NewGuid(), null!)).IsError);
    }
}
