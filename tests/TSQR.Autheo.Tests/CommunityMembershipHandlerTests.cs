using Microsoft.Extensions.Logging.Abstractions;
using TSQR.Autheo.Application.IntegrationEvents;

namespace TSQR.Autheo.Tests;

public class CommunityMembershipHandlerTests
{
    private readonly FakeCommunityMembershipProjection _projection = new();

    private MemberJoinedCommunityHandler JoinHandler() =>
        new(_projection, NullLogger<MemberJoinedCommunityHandler>.Instance);

    private MemberLeftCommunityHandler LeaveHandler() =>
        new(_projection, NullLogger<MemberLeftCommunityHandler>.Instance);

    private static DateTime At(int hour) => new(2026, 1, 1, hour, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task A_delivered_MemberJoinedCommunity_is_recorded_with_its_inbox_row()
    {
        var userId = Guid.NewGuid();

        await JoinHandler().HandleAsync(
            new MemberJoinedCommunity { EventId = Guid.NewGuid(), OccurredOn = At(9), CommunityId = 7, UserId = userId },
            CancellationToken.None);

        var joined = Assert.Single(_projection.Joined);
        Assert.Equal((userId, 7), (joined.UserId, joined.CommunityId));
        Assert.Equal(At(9), joined.At);
        Assert.Empty(_projection.Left);
    }

    [Fact]
    public async Task A_delivered_MemberLeftCommunity_is_recorded_with_its_inbox_row()
    {
        var userId = Guid.NewGuid();

        await LeaveHandler().HandleAsync(
            new MemberLeftCommunity { EventId = Guid.NewGuid(), OccurredOn = At(10), CommunityId = 7, UserId = userId },
            CancellationToken.None);

        var left = Assert.Single(_projection.Left);
        Assert.Equal((userId, 7), (left.UserId, left.CommunityId));
        Assert.Equal(At(10), left.At);
        Assert.Empty(_projection.Joined);
    }

    [Fact]
    public void The_handlers_take_neither_an_inbox_nor_a_unit_of_work()
    {
        foreach (var type in new[] { typeof(MemberJoinedCommunityHandler), typeof(MemberLeftCommunityHandler) })
        {
            var parameters = Assert.Single(type.GetConstructors()).GetParameters().Select(p => p.ParameterType.Name);
            Assert.DoesNotContain("IInboxStore", parameters);
            Assert.DoesNotContain("IUnitOfWork", parameters);
        }
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    [InlineData(true, -3)]
    public async Task Join_event_without_user_or_community_leaves_the_projection_unchanged(bool hasUser, int? communityId)
    {
        await JoinHandler().HandleAsync(
            new MemberJoinedCommunity
            {
                EventId = Guid.NewGuid(),
                OccurredOn = At(9),
                CommunityId = communityId,
                UserId = hasUser ? Guid.NewGuid() : Guid.Empty,
            },
            CancellationToken.None);

        Assert.Empty(_projection.Joined);
        Assert.Empty(_projection.Left);
    }

    [Fact]
    public async Task Leave_event_without_community_leaves_the_projection_unchanged()
    {
        await LeaveHandler().HandleAsync(
            new MemberLeftCommunity
            {
                EventId = Guid.NewGuid(),
                OccurredOn = At(9),
                CommunityId = null,
                UserId = Guid.NewGuid(),
            },
            CancellationToken.None);

        Assert.Empty(_projection.Left);
        Assert.Empty(_projection.Joined);
    }
}
