using AnnualReview.Api.Auth;
using AnnualReview.Api.Data;
using AnnualReview.Api.Domain;
using System.Security.Claims;

namespace AnnualReview.Tests;

public class MeetingGuideTests
{
    static readonly TemplateItem Skill = ReviewTemplate.FindItem("skill.quality")!;
    static readonly TemplateItem Workload = ReviewTemplate.FindItem("wellbeing.workload")!;
    static readonly TemplateItem Text = ReviewTemplate.FindItem("dev.aspirations")!;

    [Theory]
    [InlineData(3, 3, Alignment.Aligned, 0)]
    [InlineData(4, 3, Alignment.Slight, 1)]
    [InlineData(2, 3, Alignment.Slight, -1)]
    [InlineData(4, 2, Alignment.Major, 2)]
    [InlineData(1, 4, Alignment.Major, -3)]
    public void Classifies_the_gap(int self, int manager, Alignment expected, int gap)
    {
        var g = MeetingGuide.Analyse(Skill, "skills", self, manager);
        Assert.Equal(expected, g.Alignment);
        Assert.Equal(gap, g.Gap);
        Assert.NotEmpty(g.Prompts);
    }

    [Fact]
    public void Item_specific_prompts_are_kept_after_the_gap_prompts()
    {
        var g = MeetingGuide.Analyse(Skill, "skills", 4, 2);
        Assert.Equal(Skill.Prompts!.Last(), g.Prompts.Last());
        Assert.Contains(g.Prompts, p => p.Contains("exemples concrets"));
    }

    [Fact]
    public void Direction_of_the_gap_changes_the_questions()
    {
        var higher = MeetingGuide.Analyse(Skill, "skills", 4, 2).Prompts;
        var lower = MeetingGuide.Analyse(Skill, "skills", 2, 4).Prompts;
        Assert.NotEqual(higher[0], lower[0]);
    }

    [Fact]
    public void Low_wellbeing_is_an_attention_point_even_when_aligned()
    {
        var g = MeetingGuide.Analyse(Workload, "wellbeing", 2, 2);
        Assert.Equal(Alignment.Aligned, g.Alignment);
        Assert.True(g.Attention);
        Assert.False(MeetingGuide.Analyse(Skill, "skills", 2, 2).Attention);
        Assert.True(MeetingGuide.Analyse(Skill, "skills", 1, 1).Attention);
    }

    [Fact]
    public void Missing_answer_and_text_items()
    {
        Assert.Equal(Alignment.Missing, MeetingGuide.Analyse(Skill, "skills", 3, null).Alignment);
        var t = MeetingGuide.Analyse(Text, "development", null, null);
        Assert.Equal(Alignment.NotApplicable, t.Alignment);
        Assert.Contains(t.Prompts, p => p.Contains("surprend"));
    }

    [Fact]
    public void Major_gaps_come_first()
    {
        var major = MeetingGuide.Analyse(Skill, "skills", 4, 1);
        var aligned = MeetingGuide.Analyse(Skill, "skills", 3, 3);
        Assert.True(MeetingGuide.Priority(major) < MeetingGuide.Priority(aligned));
    }

    [Fact]
    public void Manager_labels_use_the_first_name()
    {
        Assert.Equal("La qualité du travail de Luca", ReviewTemplate.Personalize(Skill.ManagerLabel, "Luca Gerber"));
    }

    [Theory]
    [InlineData(@"CDI\JDupont", "jdupont", null)]
    [InlineData("Jean.Dupont@cdi.ch", "jean.dupont", "jean.dupont@cdi.ch")]
    [InlineData("jdupont", "jdupont", null)]
    public void Account_names_are_normalised(string name, string login, string? email)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "test"));
        Assert.Equal((login, email), AuthSetup.AccountKey(principal));
    }
}

public class PermissionTests
{
    static readonly Employee Emp = new() { Id = 1 }, Mgr = new() { Id = 2 }, Hr = new() { Id = 3, IsHr = true }, Other = new() { Id = 4 };

    static Review NewReview() => new()
    {
        EmployeeId = 1, ManagerId = 2,
        Campaign = new Campaign { Status = CampaignStatus.Open },
    };

    [Fact]
    public void Nobody_sees_the_other_side_before_the_meeting()
    {
        var r = NewReview();
        r.SelfStatus = FormStatus.Submitted;
        r.ManagerStatus = FormStatus.Submitted;

        var e = ReviewPermissions.For(r, Emp);
        var m = ReviewPermissions.For(r, Mgr);
        Assert.True(e.CanSeeSelf);
        Assert.False(e.CanSeeManager);
        Assert.False(m.CanSeeSelf);
        Assert.True(m.CanSeeManager);
        Assert.True(m.CanStartMeeting);
        Assert.False(e.CanStartMeeting);

        r.MeetingStatus = MeetingStatus.InProgress;
        Assert.True(ReviewPermissions.For(r, Emp).CanSeeManager);
        Assert.True(ReviewPermissions.For(r, Mgr).CanSeeSelf);
        Assert.True(ReviewPermissions.For(r, Mgr).CanEditMeeting);
        Assert.False(ReviewPermissions.For(r, Emp).CanEditMeeting);
    }

    [Fact]
    public void Meeting_needs_both_evaluations()
    {
        var r = NewReview();
        r.SelfStatus = FormStatus.Submitted;
        Assert.False(ReviewPermissions.For(r, Mgr).CanStartMeeting);
    }

    [Fact]
    public void Hr_sees_contents_only_once_completed_and_strangers_nothing()
    {
        var r = NewReview();
        r.MeetingStatus = MeetingStatus.InProgress;
        Assert.False(ReviewPermissions.For(r, Hr).CanViewMeeting);
        r.MeetingStatus = MeetingStatus.Completed;
        Assert.True(ReviewPermissions.For(r, Hr).CanViewMeeting);
        Assert.Equal(ReviewRole.None, ReviewPermissions.For(r, Other).Role);
    }

    [Fact]
    public void Closed_campaign_is_read_only()
    {
        var r = NewReview();
        r.Campaign.Status = CampaignStatus.Closed;
        Assert.False(ReviewPermissions.For(r, Emp).CanEditSelf);
        Assert.False(ReviewPermissions.For(r, Mgr).CanEditManager);
    }
}
