using System.Threading.Channels;
using ITMartinSnak.Domain;

namespace ITMartinSnak.Application;

// One room's messages and tasks on disk (two small JSON files per room in Infrastructure).
public interface IGroupStore
{
    List<Message> LoadMessages();
    void SaveMessages(IReadOnlyList<Message> messages);
    List<TaskItem> LoadTasks();
    void SaveTasks(IReadOnlyList<TaskItem> tasks);
    List<SharedFile> LoadFiles();
    void SaveFiles(IReadOnlyList<SharedFile> files);
    List<Idea> LoadIdeas();
    void SaveIdeas(IReadOnlyList<Idea> ideas);
    List<Seen> LoadSeen();
    Dictionary<string, List<long>> LoadMine();
    List<Profile> LoadProfiles();
    void SaveProfiles(IReadOnlyList<Profile> profiles);
    void SaveMine(IReadOnlyDictionary<string, List<long>> mine);
    void SaveSeen(IReadOnlyList<Seen> seen);
    /// <summary>Writes the content; false (and nothing kept) when it is empty or bigger than <paramref name="maxBytes"/>.</summary>
    Task<bool> WriteContentAsync(string storedName, Stream content, long maxBytes, CancellationToken ct);
    Stream? OpenContent(string storedName);
    void DeleteContent(string storedName);
}

// The list of rooms, and a store per room.
public interface IRoomStore
{
    List<Room> LoadRooms();
    void SaveRooms(IReadOnlyList<Room> rooms);
    IGroupStore For(string roomId);
    void DeleteRoomData(string roomId);
}

// Everyone with a room open gets each change in that room at once (server-sent events in Infrastructure).
public interface ILiveFeed
{
    void Send(string room, string kind, object data);
    (Guid Id, ChannelReader<string> Reader) Join(string room);
    void Leave(Guid id);
}

// Push to the phones (WebPush in Infrastructure). A phone belongs to one room, or to the host ("" = every room).
public interface IPushSender
{
    string PublicKey { get; }
    /// <param name="host">The phone is Martin's (set up while he was logged in) - his own messages never ping it.</param>
    void Subscribe(string room, string endpoint, string p256dh, string auth, string name, bool host = false);
    void Unsubscribe(string endpoint);
    /// <summary>"Slå fra" in one room (2026-12-01): only that room - before, it silenced the phone in every room.</summary>
    void UnsubscribeRoom(string endpoint, string room) { }
    /// <summary>To the room's phones and the host's phones, except the sender's own phones (PushRules.Targets); runs in the background.</summary>
    void SendToOthers(string room, PushFrom? from, string title, string body, string tag, string url);
    void ForgetRoom(string room);
    /// <summary>Per name: how many phones get beskeder from this room (for the setup view).</summary>
    IReadOnlyDictionary<string, int> PhonesPerName(string room);
}

// The title of a web page (Idéer: a pasted link gets the page's own title). Null when it cannot be fetched - never throws.
// Only public addresses are fetched, so a pasted link can never make the server look inside the home network.
public interface IPageTitles
{
    Task<string?> TitleAsync(string url, CancellationToken ct = default);
}

// Plain-text mail to a customer (SMTP in Infrastructure). False = not sent (no password set, or the mail server said no).
public interface IRoomMailer
{
    Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

// The pile in a Bogshoppen customer's room (2026-12-01): Bogshoppen Salg holds it, Snak shows it and passes on what is done.
public sealed record PileLine(int ItemId, string Line, int Count, string Deal);
public sealed record Pile(int OrderId, string Status, bool Open, int Kr, DateTime CreatedAt, DateTime ExpiresAt, string Meeting, bool MeetingOk,
    List<PileLine> Lines, int PaidKr = 0);
public sealed record PileAnswer(bool Ok, string? Error, Pile? Pile = null, string Said = "");

public interface IPiles
{
    /// <summary>Salg's address and key are set.</summary>
    bool Enabled { get; }
    /// <summary>The customer's piles, newest first; empty when Salg does not answer.</summary>
    Task<List<Pile>> ForAsync(string customer, CancellationToken ct = default);
    /// <summary>Customer "" = Martin.</summary>
    Task<PileAnswer> ActAsync(int orderId, string act, string customer, int itemId, string? text, int kr, CancellationToken ct = default);
}
