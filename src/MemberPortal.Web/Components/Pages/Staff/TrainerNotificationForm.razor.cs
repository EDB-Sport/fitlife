using System.ComponentModel.DataAnnotations;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Notification;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The form on <c>/personale/pt-forloeb</c> where a Træner writes a Notifikation to one of their members, or to all their
/// active members (#1118). Notification checks the members with Training, so the page only offers the names it lists.
/// </summary>
/// <param name="notificationClient">Notification, through the gateway, with the cookie's token.</param>
public partial class TrainerNotificationForm(INotificationClient notificationClient)
{
    /// <summary>The most characters the text may have: Notification's limit.</summary>
    public const int TextMaxLength = 500;

    private const string FormName = "send-notifikation";

    /// <summary>Gets or sets the Træner's members, each with the name to show, in the page's order.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<(Guid MemberId, string Name)> Members { get; set; } = [];

    [SupplyParameterFromForm(FormName = FormName, Name = nameof(Fields))]
    private NotificationForm? FormValues { get; set; }

    private NotificationForm Fields => FormValues ??= new NotificationForm();

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    private async Task SendAsync()
    {
        // OnValidSubmit runs only with a text, by the field's [Required]
        try
        {
            ClientResult<int> answer = await notificationClient.SendFromTrainerAsync(Fields.MemberId, Fields.Text ?? string.Empty, CancellationToken.None).ConfigureAwait(false);
            if (answer.IsOk)
            {
                ConfirmationSentence = StaffTexts.NotificationSent(answer.Value);
                return;
            }

            ErrorSentence = StaffTexts.ForNotificationCode(answer.Code);
        }
        catch (NotificationUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    internal sealed class NotificationForm
    {
        // Empty means all the Træner's active members
        public Guid? MemberId { get; set; }

        [Required(ErrorMessage = StaffTexts.NotificationTextMissing)]
        [StringLength(TextMaxLength, ErrorMessage = StaffTexts.NotificationTextTooLong)]
        public string? Text { get; set; }
    }
}
