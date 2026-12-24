using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>One page, or only the size, of a list a manager has already loaded.</summary>
    public static class ListPage
    {
        public const int MaxLimit = 200;

        /// <summary>
        /// With neither limit nor offset the list is returned unchanged, as callers from before paging expect.
        /// Otherwise it is put in a stable order and one page of at most <see cref="MaxLimit"/> is returned.
        /// </summary>
        public static OASISResult<IEnumerable<T>> Apply<T, TKey>(OASISResult<IEnumerable<T>> result, int? limit, int offset, Func<T, TKey> order)
        {
            if (result.IsError || result.Result == null || (limit == null && offset <= 0))
                return result;

            result.Result = result.Result.OrderBy(order)
                .Skip(Math.Max(0, offset))
                .Take(Math.Clamp(limit ?? MaxLimit, 1, MaxLimit))
                .ToList();
            return result;
        }

        public static OASISResult<int> Count<T>(OASISResult<IEnumerable<T>> result) => new OASISResult<int>
        {
            IsError = result.IsError,
            Message = result.Message,
            Result = result.IsError ? 0 : result.Result?.Count() ?? 0
        };
    }
}
