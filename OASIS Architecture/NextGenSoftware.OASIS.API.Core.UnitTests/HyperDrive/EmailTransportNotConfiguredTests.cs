using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

// EmailManager's settings are static and any avatar flow can reset them, so this runs with nothing else.
[CollectionDefinition("Email settings", DisableParallelization = true)]
[Collection("Email settings")]
public sealed class EmailTransportNotConfiguredTests
{
    [Fact]
    public void SynchronousEmailSendFailsExplicitlyWhenEmailTransportIsNotConfigured()
    {
        string oasisKey = Environment.GetEnvironmentVariable("OASIS_RESEND_KEY");
        string resendKey = Environment.GetEnvironmentVariable("RESEND_API_KEY");

        try
        {
            Environment.SetEnvironmentVariable("OASIS_RESEND_KEY", null);
            Environment.SetEnvironmentVariable("RESEND_API_KEY", null);
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    Email = new EmailSettings
                    {
                        DisableAllEmails = false,
                        EmailFrom = "noreply@example.test"
                    }
                }
            };
            EmailManager.Initialize(dna);

            Action send = () => EmailManager.Send("player@example.test", "subject", "body");

            send.Should().Throw<InvalidOperationException>()
                .WithMessage("*No Resend API key is configured*");
        }
        finally
        {
            Environment.SetEnvironmentVariable("OASIS_RESEND_KEY", oasisKey);
            Environment.SetEnvironmentVariable("RESEND_API_KEY", resendKey);
        }
    }
}
