using System;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters
{
    /// <summary>
    /// Answers a deleted record like one that does not exist. The managers tell the two apart, because a deleted id is still
    /// taken; an API caller, who may not be allowed to see the record at all, is not told.
    /// </summary>
    public sealed class DeletedRecordAnswerFilter : IResultFilter
    {
        public void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is not ObjectResult { Value: { } value }) return;
            if (Conceal(value)) return;
            // OASISHttpResponseMessage<T> carries the OASISResult<T> in its Result property.
            var inner = value.GetType().GetProperty("Result", BindingFlags.Public | BindingFlags.Instance);
            if (inner != null && IsOASISResult(inner.PropertyType) && inner.GetValue(value) is { } result) Conceal(result);
        }

        public void OnResultExecuted(ResultExecutedContext context)
        {
        }

        private static bool Conceal(object result)
        {
            if (!IsOASISResult(result.GetType())) return false;
            var code = result.GetType().GetProperty(nameof(OASISResult<object>.ErrorCode));
            if (code.GetValue(result) as string == DeletedRecords.ErrorCode)
                code.SetValue(result, DeletedRecords.PublicErrorCode(DeletedRecords.ErrorCode));
            return true;
        }

        private static bool IsOASISResult(Type type)
        {
            for (; type != null; type = type.BaseType)
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(OASISResult<>)) return true;
            return false;
        }
    }
}
