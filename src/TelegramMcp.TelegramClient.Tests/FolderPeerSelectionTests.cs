namespace Sulimov.TelegramMcp.TelegramClient.Tests;

using System.Collections.Concurrent;
using TL;

[TestClass]
public sealed class FolderPeerSelectionTests
{
    [TestMethod]
    public void IncludesUserWhenMatchingFolderRuleIsEnabled()
    {
        DialogFilter filter = new()
        {
            flags = DialogFilter.Flags.contacts,
        };
        User user = new()
        {
            id = 42,
            access_hash = 123,
            flags = User.Flags.contact,
        };
        Dictionary<(Type PeerType, long Id), InputPeer> peers = [];

        FolderMessageSearchService.AddUserPeerIfIncluded(user, filter, peers);

        Assert.AreEqual(1, peers.Count);
        Assert.IsTrue(peers.Values.Single() is InputPeerUser);
    }

    [TestMethod]
    public void WarnsWhenChatsWithoutPublicLinksAreExcluded()
    {
        ConcurrentQueue<string> warnings = new();
        InputPeer[] peers =
        [
            new InputPeerUser(1, 10),
            new InputPeerChat(2),
            new InputPeerChannel(3, 30),
        ];

        IReadOnlyList<InputPeer> supported = FolderMessageSearchService.GetLinkSupportedPeers(peers, warnings);

        Assert.AreEqual(1, supported.Count);
        Assert.AreEqual("Skipped 2 chats without public message links.", warnings.Single());
    }

    [TestMethod]
    public void IncludesMatchingChannelFromDialog()
    {
        Channel channel = new()
        {
            id = 42,
            access_hash = 123,
            flags = Channel.Flags.broadcast,
        };
        Messages_Dialogs dialogs = new() { chats = new() { [42] = channel } };
        Dialog dialog = new() { peer = new PeerChannel { channel_id = 42 } };
        DialogFilter filter = new() { flags = DialogFilter.Flags.broadcasts };
        Dictionary<(Type PeerType, long Id), InputPeer> peers = [];

        FolderMessageSearchService.AddDialogPeerIfIncluded(dialogs, dialog, filter, peers);

        var peer = peers.Values.Single() as InputPeerChannel;
        Assert.IsNotNull(peer);
        Assert.AreEqual(42L, peer.channel_id);
        Assert.AreEqual(123L, peer.access_hash);
    }

    [TestMethod]
    public void CreatesFoundMessageFromEachSearchResponseType()
    {
        Channel channel = new() { id = 42, title = "Channel", username = "channel" };
        Dictionary<long, ChatBase> chats = new() { [42] = channel };
        Messages_MessagesBase[] responses =
        [
            new Messages_Messages { chats = chats },
            new Messages_MessagesSlice { chats = chats },
            new Messages_ChannelMessages { chats = chats },
        ];
        Message message = new() { id = 7, date = DateTime.UnixEpoch, message = "word" };
        FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

        foreach (Messages_MessagesBase response in responses)
        {
            FoundMessage? result = FolderMessageSearchService.CreateFoundMessage(
                response, new InputPeerChannel(42, 123), message, request, out (long PeerId, int MessageId) key);

            Assert.IsNotNull(result);
            Assert.AreEqual("https://t.me/channel/7", result.Link);
            Assert.AreEqual("Channel", result.ChatTitle);
            Assert.AreEqual((42L, 7), key);
        }
    }

    [TestMethod]
    public void DoesNotUseAnotherChannelFromSearchResponse()
    {
        Channel otherChannel = new() { id = 43, title = "Other" };
        Messages_Messages response = new() { chats = new() { [43] = otherChannel } };
        Message message = new() { id = 7, date = DateTime.UnixEpoch, message = "word" };
        FolderSearchRequest request = new("folder", ["word"], MatchMode.Any, DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow, 10, 10);

        FoundMessage? result = FolderMessageSearchService.CreateFoundMessage(
            response, new InputPeerChannel(42, 123), message, request, out _);

        Assert.IsNull(result);
    }

    [TestMethod]
    public void ExpandsTelegramBoundsByOneSecondForInclusivePeriod()
    {
        DateTimeOffset from = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        DateTimeOffset to = from.AddHours(1);

        Assert.AreEqual(from.UtcDateTime.AddSeconds(-1), FolderMessageSearchService.GetTelegramLowerDate(from));
        Assert.AreEqual(to.UtcDateTime.AddSeconds(1), FolderMessageSearchService.GetTelegramUpperDate(to));
    }
}
