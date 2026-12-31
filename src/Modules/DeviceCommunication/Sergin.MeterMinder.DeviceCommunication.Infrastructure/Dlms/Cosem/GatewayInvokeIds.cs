using System.Collections.Concurrent;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The invoke ids of what is sent to the meters behind a gateway, the operator's requests and the Connector's own reads alike.
/// The gateway's connection stays open when a meter times out, so its answer may still come during the meter's next request.
/// Each request therefore carries another id than the ones before it, and <see cref="Answers"/> tells a late answer apart.
/// The operator's requests to a DCU that signs in with a password carry them too.
/// </summary>
internal sealed class GatewayInvokeIds
{
    /// <summary>
    /// What any other request to a device on its own connection carries, and the first read of a DCU that signs in with a password.
    /// Its answers are not checked. <see cref="Next"/> never gives it, so a late one is told apart from those that are.
    /// </summary>
    public const string Direct = "C1";

    // Of the 16 invoke ids, the library takes 0 (association) and 1 (frame counter).
    private const int First = 2;
    private const int Count = 14;

    private readonly ConcurrentDictionary<Guid, int> last = new();

    /// <summary>The invoke id and priority of the next request to this device: C2 to CF, then C2 again.</summary>
    public string Next(Guid profileId)
    {
        int count = last.AddOrUpdate(profileId, 0, static (_, previous) => (previous + 1) % Count);

        return string.Create(CultureInfo.InvariantCulture, $"C{First + count:X}");
    }

    /// <summary>
    /// False when the answer, or any block of it, carries an invoke id (the low four bits) other than the request's. An answer
    /// without one is left to the caller, who reads no result in it.
    /// </summary>
    public static bool Answers(string[] responses, string invokeId)
    {
        ArgumentNullException.ThrowIfNull(responses);
        ArgumentException.ThrowIfNullOrEmpty(invokeId);

        return responses.All(response => Carries(response, invokeId));
    }

    private static bool Carries(string response, string invokeId)
    {
        try
        {
            string? answered = XElement.Parse(response).Descendants("InvokeIdAndPriority").FirstOrDefault()?.Attribute("Value")?.Value;

            return answered is not { Length: > 0 } || char.ToUpperInvariant(answered[^1]) == char.ToUpperInvariant(invokeId[^1]);
        }
        catch (XmlException)
        {
            return true;
        }
    }
}
