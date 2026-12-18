using Microsoft.Extensions.Logging.Abstractions;
using TSQR.Autheo.Application.IntegrationEvents;

namespace TSQR.Autheo.Tests;

public class CommunityMembershipHandlerTests
{
    private const string Consumer = "tsqr-autheo.community-membership";

    private readonly FakeInboxStore _inbox = new();
    private readonly FakeCommunityMembershipProjection _projection = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    private MemberJoinedCommunityHandler JoinHandler() =>
        new(_inbox, _projection, _unitOfWork, NullLogger<MemberJoinedCommunityHandler>.Instance);

    private MemberLeftCommunityHandler LeaveHandler() =>
        new(_inbox, _projection, _unitOfWork, NullLogger<MemberLeftCommunityHandler>.Instance);

    private static DateTime At(int hour) => new(2026, 1, 1, hour, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task MemberJoined_applies_the_membership_and_saves()
    {
        var userId = Guid.NewGuid();
        var eventId = Guid.NewGuid();

        await JoinHandler().HandleAsync(
            new MemberJoinedCommunity { EventId = eventId, OccurredOn = At(9), CommunityId = 7, UserId = userId },
            CancellationToken.None);

        var joined = Assert.Single(_projection.Joined);
        Assert.Equal((userId, 7), (joined.UserId, joined.CommunityId));
        Assert.Equal(At(9), joined.At);
        Assert.Empty(_projection.Left);
        Assert.Equal(Consumer, Assert.Single(_inbox.Recorded, r => r.EventId == eventId).Consumer);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task MemberLeft_applies_the_leave_and_saves()
    {
        var userId = Guid.NewGuid();
        var eventId = Guid.NewGuid();

        await LeaveHandler().HandleAsync(
            new MemberLeftCommunity { EventId = eventId, OccurredOn = At(10), CommunityId = 7, UserId = userId },
            CancellationToken.None);

        var left = Assert.Single(_projection.Left);
        Assert.Equal((userId, 7), (left.UserId, left.CommunityId));
        Assert.Equal(At(10), left.At);
        Assert.Empty(_projection.Joined);
        Assert.Equal(Consumer, Assert.Single(_inbox.Recorded, r => r.EventId == eventId).Consumer);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Duplicate_event_id_does_not_touch_the_projection()
    {
        var userId = Guid.NewGuid();
        var joined = new MemberJoinedCommunity
        {
            EventId = Guid.NewGuid(),
            OccurredOn = At(9),
            CommunityId = 7,
            UserId = userId,
        };
        await JoinHandler().HandleAsync(joined, CancellationToken.None);

        await JoinHandler().HandleAsync(joined, CancellationToken.None);

        Assert.Single(_projection.Joined);
        Assert.Single(_inbox.Recorded);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Duplicate_leave_event_id_does_not_touch_the_projection()
    {
        var left = new MemberLeftCommunity
        {
            EventId = Guid.NewGuid(),
            OccurredOn = At(9),
            CommunityId = 7,
            UserId = Guid.NewGuid(),
        };
        await LeaveHandler().HandleAsync(left, CancellationToken.None);

        await LeaveHandler().HandleAsync(left, CancellationToken.None);

        Assert.Single(_projection.Left);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    [InlineData(true, -3)]
    public async Task Event_without_user_or_community_is_recorded_and_skipped(bool hasUser, int? communityId)
    {
        var eventId = Guid.NewGuid();
        var userId = hasUser ? Guid.NewGuid() : Guid.Empty;

        await JoinHandler().HandleAsync(
            new MemberJoinedCommunity
            {
                EventId = eventId,
                OccurredOn = At(9),
                CommunityId = communityId,
                UserId = userId,
            },
            CancellationToken.None);

        Assert.Empty(_projection.Joined);
        Assert.Empty(_projection.Left);
        Assert.Contains(_inbox.Recorded, r => r.EventId == eventId);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Leave_event_without_community_is_recorded_and_skipped()
    {
        var eventId = Guid.NewGuid();

        await LeaveHandler().HandleAsync(
            new MemberLeftCommunity
            {
                EventId = eventId,
                OccurredOn = At(9),
                CommunityId = null,
                UserId = Guid.NewGuid(),
            },
            CancellationToken.None);

        Assert.Empty(_projection.Left);
        Assert.Contains(_inbox.Recorded, r => r.EventId == eventId);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }
}
