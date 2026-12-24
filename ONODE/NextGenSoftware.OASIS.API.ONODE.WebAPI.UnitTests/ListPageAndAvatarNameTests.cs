using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class ListPageAndAvatarNameTests
    {
        private static OASISResult<IEnumerable<int>> Numbers(int count) =>
            new OASISResult<IEnumerable<int>> { Result = Enumerable.Range(1, count).Reverse().ToList() };

        [Fact]
        public void A_list_without_paging_is_returned_as_loaded()
        {
            var result = ListPage.Apply(Numbers(500), null, 0, n => n);
            Assert.Equal(500, result.Result.Count());
            Assert.Equal(500, result.Result.First());
        }

        [Theory]
        [InlineData(10, 0, 1, 10)]
        [InlineData(10, 20, 21, 10)]
        [InlineData(100000, 0, 1, ListPage.MaxLimit)]
        [InlineData(0, -5, 1, 1)]
        public void A_page_is_ordered_and_capped(int limit, int offset, int first, int count)
        {
            var page = ListPage.Apply(Numbers(500), limit, offset, n => n).Result.ToList();
            Assert.Equal(first, page[0]);
            Assert.Equal(count, page.Count);
        }

        [Fact]
        public void Count_reports_the_size_or_the_failure()
        {
            Assert.Equal(7, ListPage.Count(Numbers(7)).Result);
            var failed = ListPage.Count(new OASISResult<IEnumerable<int>> { IsError = true, Message = "no" });
            Assert.True(failed.IsError);
            Assert.Equal("no", failed.Message);
        }

        private static Task<OASISResult<IAvatar>> Found(Guid id, string name) =>
            Task.FromResult(new OASISResult<IAvatar> { Result = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = id, Username = name, Email = "private@example.test" } });

        [Fact]
        public async Task Names_answer_only_the_ids_asked_for_once_each()
        {
            var known = Guid.NewGuid();
            var missing = Guid.NewGuid();
            var asked = new List<Guid>();
            var result = await AvatarNameLookup.ResolveAsync(new[] { known, known, missing, Guid.Empty }, id =>
            {
                lock (asked) asked.Add(id);
                return id == known ? Found(id, "alice") : Task.FromResult(new OASISResult<IAvatar> { IsError = true });
            }, Task.FromResult);

            Assert.Equal(new[] { new AvatarName(known, "alice") }, result.Result);
            Assert.Equal(2, asked.Count);
        }

        [Fact]
        public async Task Names_refuse_more_than_the_limit_without_loading_anything()
        {
            var ids = Enumerable.Range(0, AvatarNameLookup.MaxIds + 1).Select(_ => Guid.NewGuid()).ToList();
            var result = await AvatarNameLookup.ResolveAsync(ids, _ => throw new InvalidOperationException("loaded"), Task.FromResult);
            Assert.True(result.IsError);
        }

        [Fact]
        public async Task A_name_that_was_not_shared_with_the_caller_is_left_out()
        {
            var shared = Guid.NewGuid();
            var hidden = Guid.NewGuid();
            var fieldHidden = Guid.NewGuid();
            var result = await AvatarNameLookup.ResolveAsync(new[] { shared, hidden, fieldHidden }, id => Found(id, "alice"),
                avatar => Task.FromResult(
                    avatar.Id == shared ? avatar
                    : avatar.Id == hidden ? null
                    : (IAvatar)new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = avatar.Id, Username = null }));

            Assert.Equal(new[] { new AvatarName(shared, "alice") }, result.Result);
        }

        [Fact]
        public void A_name_carries_no_other_field() =>
            Assert.Equal(new[] { "Id", "Username" }, typeof(AvatarName).GetProperties().Select(p => p.Name).OrderBy(n => n));
    }
}
