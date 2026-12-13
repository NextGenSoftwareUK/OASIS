using Google.Apis.Download;
using Google.Apis.Upload;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// The STARNET package store over a local folder (one sub-folder per bucket), with the same write-once rule as the cloud
/// bucket: a create never replaces an object that exists.
/// </summary>
internal sealed class LocalFolderPackageStore : ISTARNETPackageCloudStore
{
    private readonly string _root;

    public LocalFolderPackageStore(string root) => _root = root;

    public string PathOf(string bucket, string objectName) => Path.Combine(_root, bucket, objectName);

    public IEnumerable<string> Objects(string bucket)
        => Directory.Exists(Path.Combine(_root, bucket)) ? Directory.GetFiles(Path.Combine(_root, bucket)).Select(Path.GetFileName)! : Enumerable.Empty<string>();

    public Task<OASISResult<bool>> CreateObjectAsync(string bucket, string objectName, Stream content, IProgress<IUploadProgress>? progress = null)
        => Task.FromResult(CreateObject(bucket, objectName, content, progress));

    public OASISResult<bool> CreateObject(string bucket, string objectName, Stream content, IProgress<IUploadProgress>? progress = null)
    {
        Directory.CreateDirectory(Path.Combine(_root, bucket));
        try
        {
            using var file = new FileStream(PathOf(bucket, objectName), FileMode.CreateNew, FileAccess.Write);
            content.CopyTo(file);
            return new OASISResult<bool>(true);
        }
        catch (IOException) when (File.Exists(PathOf(bucket, objectName)))
        {
            return new OASISResult<bool>(false) { Message = $"The object {objectName} already exists in {bucket}; it was left unchanged." };
        }
    }

    public Task<OASISResult<bool>> DownloadObjectAsync(string bucket, string objectName, Stream destination, IProgress<IDownloadProgress>? progress = null)
        => Task.FromResult(DownloadObject(bucket, objectName, destination, progress));

    public OASISResult<bool> DownloadObject(string bucket, string objectName, Stream destination, IProgress<IDownloadProgress>? progress = null)
    {
        if (!File.Exists(PathOf(bucket, objectName)))
            return new OASISResult<bool> { IsError = true, Message = $"No object {objectName} in {bucket}." };

        using var file = File.OpenRead(PathOf(bucket, objectName));
        file.CopyTo(destination);
        return new OASISResult<bool>(true);
    }
}
