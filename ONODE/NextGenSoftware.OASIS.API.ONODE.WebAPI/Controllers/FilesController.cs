using Microsoft.AspNetCore.Http;
using System.IO;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    // Original scaffold (kept for reference):
    //using System.Threading.Tasks;
    //using Microsoft.AspNetCore.Mvc;
    //using Microsoft.Extensions.Options;
    //using NextGenSoftware.OASIS.API.Core.Helpers;
    //using NextGenSoftware.OASIS.API.Core.Managers;
    //using NextGenSoftware.OASIS.API.DNA;
    //using NextGenSoftware.OASIS.Common;
    //using System;
    //using System.Collections.Generic;
    //
    //namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
    //{
    //    [ApiController]
    //    [Route("api/files")]
    //    public class FilesController : OASISControllerBase
    //    {
    //        /*
    //        OASISDNA _settings;
    //
    //        public FilesController(IOptions<OASISDNA> OASISSettings) : base(OASISSettings)
    //        {
    //            _settings = OASISSettings.Value;
    //        }*/
    //
    //        public FilesController()
    //        {
    //            
    //        }
    //
    //        /// <summary>
    //        /// Get's all files stored for the currently logged in avatar
    //        /// </summary>
    //        /// <returns></returns>
    //        [Authorize]
    //        [HttpGet("get-all-files-stored-for-current-logged-in-avatar")]
    //        public async Task<OASISResult<List<StoredFile>>> GetAllFilesStoredForCurrentLoggedInAvatar()
    //        {
    //            // Use FilesManager for business logic
    //            return await FilesManager.Instance.GetAllFilesForAvatarAsync(Avatar.Id);
    //        }
    //
    //        /// <summary>
    //        /// Upload a file for the current avatar
    //        /// </summary>
    //        /// <param name="fileName">Name of the file</param>
    //        /// <param name="fileData">File data as byte array</param>
    //        /// <param name="contentType">MIME type of the file</param>
    //        /// <param name="metadata">Additional metadata for the file</param>
    //        /// <returns></returns>
    //        [Authorize]
    //        [HttpPost("upload-file")]
    //        public async Task<OASISResult<StoredFile>> UploadFile(string fileName, byte[] fileData, string contentType, Dictionary<string, object> metadata = null)
    //        {
    //            // Use FilesManager for business logic
    //            return await FilesManager.Instance.UploadFileAsync(Avatar.Id, fileName, fileData, contentType, metadata);
    //        }
    //
    //        /// <summary>
    //        /// Download a file by ID
    //        /// </summary>
    //        /// <param name="fileId">ID of the file to download</param>
    //        /// <returns></returns>
    //        [Authorize]
    //        [HttpGet("download-file/{fileId}")]
    //        public async Task<OASISResult<FileDownload>> DownloadFile(Guid fileId)
    //        {
    //            // Use FilesManager for business logic
    //            return await FilesManager.Instance.DownloadFileAsync(Avatar.Id, fileId);
    //        }
    //
    //        /// <summary>
    //        /// Delete a file by ID
    //        /// </summary>
    //        /// <param name="fileId">ID of the file to delete</param>
    //        /// <returns></returns>
    //        [Authorize]
    //        [HttpDelete("delete-file/{fileId}")]
    //        public async Task<OASISResult<bool>> DeleteFile(Guid fileId)
    //        {
    //            // Use FilesManager for business logic
    //            return await FilesManager.Instance.DeleteFileAsync(Avatar.Id, fileId);
    //        }
    //
    //        /// <summary>
    //        /// Get file metadata by ID
    //        /// </summary>
    //        /// <param name="fileId">ID of the file</param>
    //        /// <returns></returns>
    //        [Authorize]
    //        [HttpGet("file-metadata/{fileId}")]
    //        public async Task<OASISResult<StoredFile>> GetFileMetadata(Guid fileId)
    //        {
    //            // Use FilesManager for business logic
    //            return await FilesManager.Instance.GetFileMetadataAsync(Avatar.Id, fileId);
    //        }
    //
    //        /// <summary>
    //        /// Update file metadata
    //        /// </summary>
    //        /// <param name="fileId">ID of the file</param>
    //        /// <param name="metadata">New metadata for the file</param>
    //        /// <returns></returns>
    //        [Authorize]
    //        [HttpPut("update-file-metadata/{fileId}")]
    //        public async Task<OASISResult<bool>> UpdateFileMetadata(Guid fileId, [FromBody] Dictionary<string, object> metadata)
    //        {
    //            // Use FilesManager for business logic
    //            return await FilesManager.Instance.UpdateFileMetadataAsync(Avatar.Id, fileId, metadata);
    //        }
    //    }
    //}

    [ApiController]
    [Route("api/files")]
    public class FilesController : OASISControllerBase
    {
        /// <summary>
        /// Get all files stored for the currently logged in avatar.
        /// </summary>
        [Authorize]
        [HttpGet("get-all-files-stored-for-current-logged-in-avatar")]
        public async Task<OASISResult<List<StoredFile>>> GetAllFilesStoredForCurrentLoggedInAvatar()
        {
            return await FilesManager.Instance.GetAllFilesForAvatarAsync(AvatarId);
        }

        /// <summary>Get the number of stored files for the currently logged in avatar.</summary>
        [Authorize]
        [HttpGet("get-file-count-for-current-logged-in-avatar")]
        public Task<OASISResult<int>> GetFileCountForCurrentLoggedInAvatar() =>
            FilesManager.Instance.GetFileCountForAvatarAsync(AvatarId);

        /// <summary>
        /// Upload a file for the current avatar.
        /// </summary>
        [Authorize]
        [HttpPost("upload-file")]
        public async Task<OASISResult<StoredFile>> UploadFile(string fileName, [FromBody] byte[] fileData,
            string contentType, [FromForm] Dictionary<string, object> metadata = null, [FromQuery] string description = null)
        {
            if (fileData == null || fileData.Length == 0)
                return new OASISResult<StoredFile> { IsError = true, Message = "The request body is required. Please provide the file data (byte array)." };
            if (!string.IsNullOrWhiteSpace(description))
            {
                metadata ??= new Dictionary<string, object>();
                metadata["description"] = description.Trim();
            }
            return await FilesManager.Instance.UploadFileAsync(AvatarId, fileName, fileData, contentType, metadata);
        }

        /// <summary>
        /// Download a file by ID.
        /// </summary>
        [Authorize]
        [HttpGet("download-file/{fileId}")]
        public async Task<OASISResult<FileDownload>> DownloadFile(Guid fileId)
        {
            return await FilesManager.Instance.DownloadFileAsync(AvatarId, fileId);
        }

        /// <summary>
        /// The largest file the multipart route takes. A file is kept as base64 text in one record, which must stay
        /// inside the 16 MiB document limit of MongoDB.
        /// </summary>
        public const long MaxFileContentBytes = 10L * 1024 * 1024;

        /// <summary>Upload a file as multipart form data (field "file"), without base64 in the request.</summary>
        [Authorize]
        [HttpPost("upload-file-content")]
        [RequestSizeLimit(MaxFileContentBytes + 64 * 1024)]
        public async Task<OASISResult<StoredFile>> UploadFileContent(IFormFile file, [FromForm] string description = null)
        {
            if (file == null || file.Length == 0)
                return new OASISResult<StoredFile> { IsError = true, Message = "Send the file in the multipart field \"file\"." };
            if (file.Length > MaxFileContentBytes)
                return new OASISResult<StoredFile> { IsError = true, Message = $"The file is larger than the {MaxFileContentBytes / (1024 * 1024)} MB limit." };

            using var content = new MemoryStream((int)file.Length);
            await file.CopyToAsync(content, HttpContext.RequestAborted);
            var metadata = string.IsNullOrWhiteSpace(description) ? null : new Dictionary<string, object> { ["description"] = description.Trim() };
            return await FilesManager.Instance.UploadFileAsync(AvatarId, Path.GetFileName(file.FileName), content.ToArray(), file.ContentType, metadata);
        }

        /// <summary>
        /// A file's bytes. Always sent as an attachment of unknown type, so an uploaded page or script never runs on
        /// this origin.
        /// </summary>
        [Authorize]
        [HttpGet("download-file-content/{fileId}")]
        public async Task<IActionResult> DownloadFileContent(Guid fileId)
        {
            var download = await FilesManager.Instance.DownloadFileAsync(AvatarId, fileId);
            if (download.IsError || download.Result == null)
                return NotFound(new OASISResult<bool> { IsError = true, Message = download.Message });
            return File(download.Result.Data, "application/octet-stream", download.Result.FileName);
        }

        /// <summary>
        /// Delete a file by ID.
        /// </summary>
        [Authorize]
        [HttpDelete("delete-file/{fileId}")]
        public async Task<OASISResult<bool>> DeleteFile(Guid fileId)
        {
            return await FilesManager.Instance.DeleteFileAsync(AvatarId, fileId);
        }

        /// <summary>
        /// Get file metadata by ID.
        /// </summary>
        [Authorize]
        [HttpGet("file-metadata/{fileId}")]
        public async Task<OASISResult<StoredFile>> GetFileMetadata(Guid fileId)
        {
            return await FilesManager.Instance.GetFileMetadataAsync(AvatarId, fileId);
        }

        /// <summary>
        /// Update file metadata.
        /// </summary>
        [Authorize]
        [HttpPut("update-file-metadata/{fileId}")]
        public async Task<OASISResult<bool>> UpdateFileMetadata(Guid fileId, [FromBody] Dictionary<string, object> metadata)
        {
            if (metadata == null)
                return new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide a valid JSON object with metadata key-value pairs." };
            return await FilesManager.Instance.UpdateFileMetadataAsync(AvatarId, fileId, metadata);
        }
    }
}

