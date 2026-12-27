using System.Collections.Concurrent;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>What happened at the Goldcard DCUs of this process, all of them together, for tests to look at.</summary>
internal sealed class GoldcardRecord
{
    private int logins;
    private int heartbeatAnswers;
    private int signIns;
    private int refusedSignIns;
    private int refusedRequests;
    private int pushesSent;
    private int confirmations;
    private int mostRequestsAtOnce;
    private int reboots;
    private readonly ConcurrentQueue<byte> logUploads = new();

    /// <summary>The logins that were answered.</summary>
    public int Logins => Volatile.Read(ref logins);

    public int HeartbeatAnswers => Volatile.Read(ref heartbeatAnswers);

    /// <summary>The sign-ins that were accepted.</summary>
    public int SignIns => Volatile.Read(ref signIns);

    public int RefusedSignIns => Volatile.Read(ref refusedSignIns);

    /// <summary>Requests before a sign-in, to an address no meter has, and sign-ins sent to a meter instead of the DCU.</summary>
    public int RefusedRequests => Volatile.Read(ref refusedRequests);

    /// <summary>The pushes sent, repeated ones included.</summary>
    public int PushesSent => Volatile.Read(ref pushesSent);

    /// <summary>The confirmations of a push that came in, wrong ones and pushes sent back included.</summary>
    public int Confirmations => Volatile.Read(ref confirmations);

    /// <summary>
    /// The most requests one DCU and its meters ever had received and not yet answered, sign-ins and releases included: a release
    /// sent after a request timed out counts beside that request while its answer is held back. A request to a silent meter does
    /// not count as waiting once it is that meter's turn, since no answer will come.
    /// </summary>
    public int MostRequestsAtOnce => Volatile.Read(ref mostRequestsAtOnce);

    /// <summary>The restarts that a request asked for.</summary>
    public int Reboots => Volatile.Read(ref reboots);

    /// <summary>The number of each log file whose upload was asked for, 255 for all of them. Nothing is uploaded.</summary>
    public IReadOnlyCollection<byte> LogUploads => logUploads;

    public void LoggedIn() => Interlocked.Increment(ref logins);

    public void HeartbeatAnswered() => Interlocked.Increment(ref heartbeatAnswers);

    public void SignedIn() => Interlocked.Increment(ref signIns);

    public void SignInRefused() => Interlocked.Increment(ref refusedSignIns);

    public void RequestRefused() => Interlocked.Increment(ref refusedRequests);

    public void PushSent() => Interlocked.Increment(ref pushesSent);

    public void Confirmed() => Interlocked.Increment(ref confirmations);

    public void Rebooted() => Interlocked.Increment(ref reboots);

    public void LogUploaded(byte file) => logUploads.Enqueue(file);

    /// <summary>One DCU has this many requests to answer now.</summary>
    public void Waiting(int requests)
    {
        int most = MostRequestsAtOnce;
        while (requests > most)
        {
            int seen = Interlocked.CompareExchange(ref mostRequestsAtOnce, requests, most);
            if (seen == most)
            {
                return;
            }

            most = seen;
        }
    }
}
