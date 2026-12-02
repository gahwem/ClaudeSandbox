using AnnualReview.Api.Data;

namespace AnnualReview.Api.Domain;

public enum ReviewRole { None, Employee, Manager, Hr }

/// <summary>
/// Who may see and do what on one review. All rules live here so they can be read (and tested) in one place.
/// Key rule: neither side sees the other's evaluation before the meeting starts, and the meeting can only start
/// once both evaluations are submitted. This avoids anchoring: each person gives their own view first.
/// </summary>
public sealed record ReviewPermissions(
    ReviewRole Role,
    bool CanEditSelf,
    bool CanEditManager,
    bool CanSeeSelf,
    bool CanSeeManager,
    bool CanStartMeeting,
    bool CanViewMeeting,
    bool CanEditMeeting,
    bool CanReopenMeeting,
    bool CanSign,
    bool CanReopenAsHr)
{
    public static ReviewPermissions For(Review r, Employee me)
    {
        var role = r.EmployeeId == me.Id ? ReviewRole.Employee
            : r.ManagerId == me.Id ? ReviewRole.Manager
            : me.IsHr ? ReviewRole.Hr
            : ReviewRole.None;

        var open = r.Campaign.Status == CampaignStatus.Open;
        var meetingStarted = r.MeetingStatus != MeetingStatus.NotStarted;
        var completed = r.MeetingStatus == MeetingStatus.Completed;
        var bothSubmitted = r.SelfStatus == FormStatus.Submitted && r.ManagerStatus == FormStatus.Submitted;
        var isEmployee = role == ReviewRole.Employee;
        var isManager = role == ReviewRole.Manager;

        return new ReviewPermissions(
            role,
            CanEditSelf: isEmployee && open && r.SelfStatus != FormStatus.Submitted,
            CanEditManager: isManager && open && r.ManagerStatus != FormStatus.Submitted,
            CanSeeSelf: isEmployee || (isManager && meetingStarted) || (role == ReviewRole.Hr && completed),
            CanSeeManager: isManager || (isEmployee && meetingStarted) || (role == ReviewRole.Hr && completed),
            CanStartMeeting: isManager && open && bothSubmitted && !meetingStarted,
            CanViewMeeting: ((isEmployee || isManager) && meetingStarted) || (role == ReviewRole.Hr && completed),
            CanEditMeeting: isManager && open && r.MeetingStatus == MeetingStatus.InProgress,
            CanReopenMeeting: isManager && open && completed && r.EmployeeSignedAt == null && r.ManagerSignedAt == null,
            CanSign: completed && ((isEmployee && r.EmployeeSignedAt == null) || (isManager && r.ManagerSignedAt == null)),
            CanReopenAsHr: me.IsHr && !isEmployee && open);
    }
}
