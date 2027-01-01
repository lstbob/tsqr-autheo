using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class ListUserRolesHandlerTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 501)]
    [InlineData(1, -5)]
    public async Task An_invalid_page_request_is_refused(int page, int pageSize)
    {
        var reader = new RecordingUserRoleReader();

        var result = await new ListUserRolesHandler(reader).ExecuteAsync(new ListUserRolesQuery(page, pageSize));

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Empty(reader.Calls);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 500)]
    public async Task A_valid_page_request_is_passed_to_the_reader(int page, int pageSize)
    {
        var reader = new RecordingUserRoleReader();

        var result = await new ListUserRolesHandler(reader).ExecuteAsync(new ListUserRolesQuery(page, pageSize));

        Assert.True(result.IsSuccess);
        Assert.Equal([(page, pageSize)], reader.Calls);
        Assert.Same(reader.Page, result.Value);
    }

    [Fact]
    public async Task The_defaults_are_page_1_and_pageSize_100()
    {
        var reader = new RecordingUserRoleReader();

        var result = await new ListUserRolesHandler(reader).ExecuteAsync(new ListUserRolesQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal([(1, 100)], reader.Calls);
    }

    private sealed class RecordingUserRoleReader : IUserRoleReader
    {
        public List<(int Page, int PageSize)> Calls { get; } = [];
        public UserRolePage Page { get; } = new(
            Items: [new UserRoleRow(Guid.NewGuid(), "Admin")], Page: 1, PageSize: 100, TotalCount: 1);

        public Task<UserRolePage> ListNonRegularAsync(int page, int pageSize, CancellationToken ct = default)
        {
            Calls.Add((page, pageSize));
            return Task.FromResult(Page);
        }
    }
}
