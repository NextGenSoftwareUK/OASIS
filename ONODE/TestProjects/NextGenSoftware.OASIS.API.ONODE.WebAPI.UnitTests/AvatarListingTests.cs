using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.Routing;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>Only Wizards list every avatar; everyone else searches the directory a page at a time.</summary>
    public class AvatarListingTests
    {
        private static readonly FieldInfo AllowedTypes =
            typeof(global::AuthorizeAttribute).GetField("_avatarTypes", BindingFlags.Instance | BindingFlags.NonPublic);

        [Fact]
        public void EveryRouteThatListsAllAvatarsIsForWizardsOnly()
        {
            var listings = typeof(AvatarProfileController).GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>(true).Any(a => a.Template != null && a.Template.StartsWith("get-all-avatar", StringComparison.Ordinal)))
                .ToList();

            Assert.True(listings.Count >= 8, $"Only {listings.Count} listing routes were found.");
            var open = listings.Where(m => !m.GetCustomAttributes<global::AuthorizeAttribute>(true)
                    .Any(a => AllowedTypes.GetValue(a) is IList<AvatarType> types && types.Count == 1 && types[0] == AvatarType.Wizard))
                .Select(m => m.Name).ToList();
            Assert.True(open.Count == 0, "Open to any avatar: " + string.Join(", ", open));
        }

        [Fact]
        public void DirectoryPagesAreOrderedAndDoNotOverlap()
        {
            var people = Enumerable.Range(0, 45).Select(i => (IAvatar)new Avatar
            {
                Id = Guid.NewGuid(), Username = $"person{(i * 7) % 45:D2}", IsActive = true
            }).ToList();
            people.Add(new Avatar { Id = Guid.NewGuid(), Username = "aaa-inactive", IsActive = false });

            var pages = Enumerable.Range(1, 3).Select(p => AvatarProfileController.DirectoryPage(people, p).Select(a => a.Username).ToList()).ToList();

            Assert.Equal(new[] { 20, 20, 5 }, pages.Select(p => p.Count));
            Assert.Equal(Enumerable.Range(0, 45).Select(i => $"person{i:D2}"), pages.SelectMany(p => p));
            Assert.Empty(AvatarProfileController.DirectoryPage(people, 4));
            Assert.Equal(pages[0], AvatarProfileController.DirectoryPage(people, 0).Select(a => a.Username));
        }
    }
}
