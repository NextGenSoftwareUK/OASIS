using System.Text.Json.Serialization;

namespace NextGenSoftware.OASIS.Common
{
    public class OASISResult<T>
    // where T : IHolon
    {
        private bool _isError = false;
        private bool _isWarning = false;
        private string _message = "";

        //public List<OASISResult<T2>> InnerResults { get; set; } = new List<OASISResult<T2>>();

        //TODO: Finish implementing later... :)
        public int ResultsCount { get; set; }
        //public int ResultsCount
        //{
        //    get
        //    {
        //        if (typeof(T) == typeof(IEnumerable<T>))
        //        {
        //            return T.Count;
        //        }

        //        IEnumerable<T> list = T as IEnumerable<T>;


        //    }
        //}

        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public int SavedCount { get; set; }
        public int LoadedCount { get; set; }
        public int DeletedCount { get; set; }
        public bool HasAnyHolonsChanged { get; set; }

        public List<string> InnerMessages { get; set; } = new List<string>();
        public List<string> StackTraces { get; set; } = new List<string>();

        [JsonIgnore]
        public Exception Exception { get; set; }

        public Dictionary<string, string> MetaData { get; set; } = new Dictionary<string, string>();

        public string ErrorCode { get; set; }

        public bool IsError
        {
            get
            {
                return _isError;
            }

            set
            {
                _isError = value;

                //if (value && ErrorCount == 0)
                //    ErrorCount = 1;

                //if (ErrorHandling.ThrowExceptionsOnErrors && !string.IsNullOrEmpty(Message))
                //    throw new Exception(Message);
            }
        }

        /// <summary>Set when a copy answered because the main store was unavailable: the time the copy was last
        /// confirmed as matching the main store. Null for an answer from the main store.</summary>
        public System.DateTime? CopyAsOfUtc { get; set; }

        public bool IsWarning
        {
            get
            {
                return _isWarning;
            }

            set
            {
                _isWarning = value;

                //if (ErrorHandling.ThrowExceptionsOnWarnings && !string.IsNullOrEmpty(Message))
                //    throw new Exception(Message);
            }
        }

        public bool IsSaved { get; set; }
        public bool IsLoaded { get; set; }
        public bool IsDeleted { get; set; }

        public string Message
        {
            get
            {
                return _message;
            }
            set
            {
                _message = value;

                //if (ErrorHandling.ThrowExceptionsOnErrors && IsError)
                //    throw new Exception(Message);
            }
        }

        public string DetailedMessage { get; set; }

        public T Result { get; set; }

        public OASISResult()
        {

        }

        public OASISResult(T value)
        {
            Result = value;
        }
    }
}