using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http.Features;

namespace NextGenSoftware.OASIS.API.RestTransport
{
    /// <summary>The next piece of an uploaded file, or an empty piece when there is no more.</summary>
    public delegate ValueTask<ReadOnlyMemory<byte>> RestUploadSource(CancellationToken cancellation);

    /// <summary>One file and its form values, to be sent to a REST route as multipart/form-data.</summary>
    public sealed record RestUpload(string FileField, string FileName, string ContentType,
        IReadOnlyDictionary<string, string> Form, RestUploadSource Source)
    {
        public static RestUpload FromStream(string fileField, string fileName, string? contentType,
            IReadOnlyDictionary<string, string> form, Stream content)
        {
            var buffer = new byte[64 * 1024];
            return new RestUpload(fileField, fileName, contentType ?? string.Empty, form,
                async cancellation => buffer.AsMemory(0, await content.ReadAsync(buffer, cancellation)));
        }
    }

    /// <summary>
    /// A multipart/form-data body that pulls the file from its source only as the REST pipeline reads it, so a caller
    /// the route refuses has sent nothing into the host, and the route's request size limit bounds what is read.
    /// </summary>
    internal sealed class RestMultipartStream : Stream, IHttpMaxRequestBodySizeFeature
    {
        private readonly RestUploadSource _source;
        private readonly byte[] _tail;
        private ReadOnlyMemory<byte> _pending;
        private long _read;
        private int _stage; // 0 head, 1 file, 2 tail, 3 done

        public RestMultipartStream(RestUpload upload)
        {
            string boundary = "oasis-" + Guid.NewGuid().ToString("N");
            ContentType = "multipart/form-data; boundary=" + boundary;
            var head = new StringBuilder();
            foreach (var value in upload.Form)
                head.Append("--").Append(boundary).Append("\r\nContent-Disposition: form-data; name=\"").Append(Header(value.Key))
                    .Append("\"\r\n\r\n").Append(value.Value).Append("\r\n");
            head.Append("--").Append(boundary).Append("\r\nContent-Disposition: form-data; name=\"").Append(Header(upload.FileField))
                .Append("\"; filename=\"").Append(Header(upload.FileName)).Append("\"\r\nContent-Type: ")
                .Append(upload.ContentType.Length == 0 ? "application/octet-stream" : Header(upload.ContentType)).Append("\r\n\r\n");
            _pending = Encoding.UTF8.GetBytes(head.ToString());
            _tail = Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n");
            _source = upload.Source;
        }

        public string ContentType { get; }

        // Kestrel's default, until the route's own [RequestSizeLimit] changes it.
        public long? MaxRequestBodySize { get; set; } = 30_000_000;
        bool IHttpMaxRequestBodySizeFeature.IsReadOnly => _read > 0;

        // Part headers are written from caller values: a quote or line break must not be able to add a part.
        private static string Header(string value) => new(value.Where(c => !char.IsControl(c) && c != '"' && c != '\\').ToArray());

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (buffer.Length == 0)
                return 0;
            while (_pending.Length == 0)
            {
                if (_stage == 3)
                    return 0;
                if (_stage == 2)
                {
                    _stage = 3;
                    return 0;
                }
                _stage = 1;
                _pending = await _source(cancellationToken);
                if (_pending.Length == 0)
                {
                    _stage = 2;
                    _pending = _tail;
                }
            }

            int count = Math.Min(buffer.Length, _pending.Length);
            _pending.Span[..count].CopyTo(buffer.Span);
            _pending = _pending[count..];
            _read += count;
            if (MaxRequestBodySize is long maximum && _read > maximum)
                throw new Microsoft.AspNetCore.Http.BadHttpRequestException("Request body too large.", 413);
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Read the body asynchronously.");
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
