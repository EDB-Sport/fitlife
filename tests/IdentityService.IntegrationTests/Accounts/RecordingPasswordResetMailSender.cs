using System.Collections.Concurrent;
using System.Threading.Channels;
using IdentityService.Application;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>
/// The faked mail sender of the endpoint tests (#1097): keeps each mail's address and token instead of sending it. It can be
/// held, like a slow mail server, until it is released.
/// </summary>
internal sealed class RecordingPasswordResetMailSender : IPasswordResetMailSender
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private readonly ConcurrentQueue<(string Email, string Token)> _mails = new();
    private readonly Channel<bool> _sent = Channel.CreateUnbounded<bool>(); // one item per mail, for WaitForMailsAsync
    private TaskCompletionSource _gate = Open();
    private int _waitedFor;

    /// <summary>Every mail "sent", in order.</summary>
    public IReadOnlyCollection<(string Email, string Token)> Mails => _mails;

    public async Task SendAsync(string email, string token, CancellationToken cancellationToken)
    {
        await _gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        _mails.Enqueue((email, token));
        _sent.Writer.TryWrite(true);
    }

    /// <summary>Holds every send until <see cref="Release"/>, like a mail server that doesn't answer.</summary>
    public void Hold()
    {
        _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Lets the held sends finish.</summary>
    public void Release()
    {
        _gate.TrySetResult();
    }

    /// <summary>Waits until <paramref name="total"/> mails in all are sent, as Identity sends them after it answers.</summary>
    /// <param name="total">How many mails <see cref="Mails"/> holds when the wait ends.</param>
    /// <returns>A task that completes when they are sent; fails the test after 10 seconds.</returns>
    public async Task WaitForMailsAsync(int total)
    {
        while (_waitedFor < total)
        {
            try
            {
                await _sent.Reader.ReadAsync().AsTask().WaitAsync(WaitLimit).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                Assert.Fail($"Only {_mails.Count} of {total} mail(s) were sent within {WaitLimit.TotalSeconds} seconds.");
            }

            _waitedFor++;
        }
    }

    private static TaskCompletionSource Open()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        return gate;
    }
}
