using System.ComponentModel.DataAnnotations;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Training;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The staff page <c>/personale/pt-forloeb</c> (#1331): the Træner's own PT-forløb in Training, each with its træningspas, a
/// form that starts one with a member and a form that adds a træningspas. The member is chosen by e-mail address as on
/// <see cref="NotificationLog"/> (#894): Identity lists the accounts and Membership maps the chosen one to its member id. The
/// times are entered and shown as on the other staff pages (<see cref="StaffTime"/>). Above them the Træner's members are in
/// two lists, active and former as Training says (#1115), each linking to the member's PT-forløb on the page.
/// </summary>
/// <param name="trainingClient">Training, through the gateway, with the cookie's token.</param>
/// <param name="identityClient">Identity, for the accounts with the role Medlem.</param>
/// <param name="membershipClient">Membership, for the chosen account's member id and the members' names.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class StaffTrainingPrograms(ITrainingClient trainingClient, IIdentityClient identityClient, IMembershipClient membershipClient)
{
    private const string StartFormName = "start-pt-forloeb";

    private const string SessionFormName = "tilfoej-traeningspas";

    // The two lists of members (#1115): the active ones first, then the former
    private static readonly (string Id, string Heading, string Empty, bool Active)[] MemberLists =
    [
        ("active-members", StaffTexts.ActiveMembersHeading, StaffTexts.NoActiveMembers, true),
        ("former-members", StaffTexts.FormerMembersHeading, StaffTexts.NoFormerMembers, false),
    ];

    [SupplyParameterFromForm(FormName = StartFormName, Name = nameof(StartFields))]
    private StartForm? StartFormValues { get; set; }

    private StartForm StartFields => StartFormValues ??= new StartForm();

    [SupplyParameterFromForm(FormName = SessionFormName, Name = nameof(SessionFields))]
    private SessionForm? SessionFormValues { get; set; }

    private SessionForm SessionFields => SessionFormValues ??= new SessionForm();

    // The accounts with the role Medlem, ordered by e-mail address as Identity orders them
    private IReadOnlyList<AccountResponse> Members { get; set; } = [];

    // Null until Training has answered, and when it can't be read
    private IReadOnlyList<TrainingProgramResponse>? Programs { get; set; }

    private IReadOnlyDictionary<Guid, string> Names { get; set; } = new Dictionary<Guid, string>();

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            IReadOnlyList<AccountResponse> accounts = await identityClient.GetAccountsAsync(CancellationToken.None).ConfigureAwait(false);
            Members = [.. accounts.Where(account => account.Roles.Contains(FitLifeRoles.Medlem, StringComparer.Ordinal))];
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }

        await LoadAsync().ConfigureAwait(false);
    }

    private async Task LoadAsync()
    {
        try
        {
            Programs = await trainingClient.GetTrainersTrainingProgramsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = StaffTexts.TrainingProgramsUnavailable;
            return;
        }

        try
        {
            Names = await membershipClient.GetNamesAsync([.. Programs.Select(program => program.MemberId)], CancellationToken.None).ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            // The list still works: each member is then shown without a name
            Names = new Dictionary<Guid, string>();
        }
    }

    // The id of a member's PT-forløb on the page, which the lists link to
    private static string ProgramAnchor(Guid memberId)
    {
        return $"pt-forloeb-{memberId}";
    }

    // The members of the Træner's active, or former, PT-forløb
    private IReadOnlyList<Guid> MembersWhoAre(bool active)
    {
        return [.. (Programs ?? []).Where(program => program.Active == active).Select(program => program.MemberId)];
    }

    // Each member of the Træner's PT-forløb with their name, for the form for a Notifikation (#1118)
    private IReadOnlyList<(Guid MemberId, string Name)> TrainersMembers =>
        [.. (Programs ?? []).Select(program => (program.MemberId, MemberName(program.MemberId)))];

    private string MemberName(Guid memberId)
    {
        return Names.GetValueOrDefault(memberId) ?? StaffTexts.MemberWithoutName;
    }

    private async Task StartAsync()
    {
        // OnValidSubmit runs only with an account, by the field's [Required]
        if (StartFields.AccountId is not Guid accountId)
        {
            return;
        }

        try
        {
            Guid? memberId = await membershipClient.GetMemberIdAsync(accountId, CancellationToken.None).ConfigureAwait(false);
            if (memberId is null)
            {
                ErrorSentence = StaffTexts.ProgramMemberNotAMember;
                return;
            }

            await SendAsync(() => trainingClient.StartTrainingProgramAsync(memberId.Value, CancellationToken.None), StaffTexts.TrainingProgramStarted).ConfigureAwait(false);
        }
        catch (MembershipUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    private async Task AddSessionAsync()
    {
        DateTimeOffset start = StaffTime.ToBooking(SessionFields.Day.GetValueOrDefault().ToDateTime(SessionFields.From.GetValueOrDefault()));
        await SendAsync(() => trainingClient.AddTrainingSessionAsync(SessionFields.MemberId.GetValueOrDefault(), start, CancellationToken.None), StaffTexts.TrainingSessionAdded)
            .ConfigureAwait(false);
    }

    // The confirmation when Training did what was asked, then the list again; otherwise the code's sentence
    private async Task<bool> SendAsync(Func<Task<ClientResult<int?>>> call, string confirmation, Func<string, string>? sentenceFor = null)
    {
        try
        {
            ClientResult<int?> answer = await call().ConfigureAwait(false);
            if (!answer.IsOk)
            {
                ErrorSentence = (sentenceFor ?? StaffTexts.ForTrainingProgramCode)(answer.Code);
                return false;
            }
        }
        catch (TrainingUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return false;
        }

        ConfirmationSentence = confirmation;
        await LoadAsync().ConfigureAwait(false);
        return true;
    }

    /// <summary>The field of the form that starts a PT-forløb: a member's account is needed.</summary>
    internal sealed class StartForm
    {
        [Required(ErrorMessage = StaffTexts.MemberRequired)]
        public Guid? AccountId { get; set; }
    }

    /// <summary>The fields of the form that adds a træningspas.</summary>
    internal sealed class SessionForm
    {
        [Required(ErrorMessage = StaffTexts.TrainingProgramRequired)]
        public Guid? MemberId { get; set; }

        [Required(ErrorMessage = "Vælg en dag.")]
        public DateOnly? Day { get; set; }

        [Required(ErrorMessage = "Vælg et tidspunkt.")]
        public TimeOnly? From { get; set; }
    }
}
