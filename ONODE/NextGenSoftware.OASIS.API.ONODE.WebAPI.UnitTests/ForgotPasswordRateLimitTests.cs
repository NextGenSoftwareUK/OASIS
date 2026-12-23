using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.RateLimiting;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>One client address gets a few forgot-password requests a minute, on both REST routes.</summary>
    public sealed class ForgotPasswordRateLimitTests
    {
        private static RateLimitPartition<string> PartitionFor(string address)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse(address);
            return ForgotPasswordRateLimit.Partition(context);
        }

        [Fact]
        public void AClientAddressGetsOnlyAFewRequestsAMinute()
        {
            var partition = PartitionFor("203.0.113.7");
            using RateLimiter limiter = partition.Factory(partition.PartitionKey);

            for (int i = 0; i < ForgotPasswordRateLimit.PermitsPerMinute; i++)
                limiter.AttemptAcquire().IsAcquired.Should().BeTrue($"request {i + 1} is within the limit");

            limiter.AttemptAcquire().IsAcquired.Should().BeFalse("the next request in the minute is over the limit");
        }

        [Fact]
        public void EachClientAddressHasItsOwnWindow()
        {
            PartitionFor("203.0.113.7").PartitionKey.Should().NotBe(PartitionFor("203.0.113.8").PartitionKey);
            PartitionFor("203.0.113.7").PartitionKey.Should().Be(PartitionFor("203.0.113.7").PartitionKey);
        }

        [Fact]
        public void BothForgotPasswordRoutesEnableThePolicy()
        {
            var routes = typeof(AvatarAuthController).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(method => method.Name == "ForgotPassword").ToList();

            routes.Should().HaveCount(2);
            routes.Should().OnlyContain(method => method.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName == ForgotPasswordRateLimit.PolicyName);
            routes.Should().OnlyContain(method => method.GetCustomAttributes<HttpPostAttribute>().Any());
        }
    }
}
