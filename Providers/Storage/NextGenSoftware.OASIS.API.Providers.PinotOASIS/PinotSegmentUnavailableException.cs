using System.IO;

namespace NextGenSoftware.OASIS.API.Providers.PinotOASIS
{
    /// <summary>The broker reported error 305: a segment it routes to is not yet ONLINE on any server. Right after an upload
    /// this is the normal state until the server has loaded the segment, so the write wait treats it as "not served yet".</summary>
    internal sealed class PinotSegmentUnavailableException : IOException
    {
        public PinotSegmentUnavailableException(string message) : base(message) { }
    }
}
