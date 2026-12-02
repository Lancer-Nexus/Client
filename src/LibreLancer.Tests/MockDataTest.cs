using System;
using System.IO;
using System.Linq;
using LibreLancer.Data;
using LibreLancer.Data.GameData.Items;
using LibreLancer.Data.IO;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Save;
using LibreLancer.Physics;
using LibreLancer.Resources;
using LibreLancer.Server;
using Xunit;

namespace LibreLancer.Tests;


public class MockDataTest
{
    // FS containing empty freelancer.ini
    // Satisfy GameDataManager constructor
    sealed class EmptyFS : BaseFileSystemProvider
    {
        public EmptyFS() => Refresh();
        class EmptyFile : VfsFile
        {
            public override Stream OpenRead() => new MemoryStream();
        }
        public override void Refresh()
        {
            Root = new VfsDirectory();
            var exe = new VfsDirectory() { Name = "EXE", Parent = Root };
            Root.Items["EXE"] = exe;
            exe.Items.Add("freelancer.ini", new EmptyFile() { Name = "freelancer.ini" });
        }
    }
    static void HashAndAdd<T>(T item, GameItemCollection<T> collection) where T : IdentifiableItem
    {
        item.CRC = FLHash.CreateID(item.Nickname);
        collection.Add(item);
    }

    static GameDataManager ConstructMockData()
    {
        // Set up backing
        // Throw error on any .sur or file access
        var convex = new ConvexShapeCollection(x => throw new InvalidOperationException("Tried to open sur"));
        var fs = new FileSystem(new EmptyFS());
        var gdm = new GameDataManager(new GameItemDb(fs), new ServerResourceManager(convex, fs));
        // Construct game data without calling LoadData()
        // Will fail on model loads etc., use for nickname/CRC lookups only
        // Each collection used must be inited manually
        gdm.Items.Equipment = new GameItemCollection<Equipment>();
        HashAndAdd(new GunEquipment
        {
            Nickname = "gun01",
            Def = null!,
            Munition = null!
        }, gdm.Items.Equipment);

        return gdm;
    }


    [Fact]
    public void CanQueryEquipment()
    {
        var mock = new MockData();
        mock.HashAndAdd(new GunEquipment
        {
            Nickname = "gun01",
            Def = null!,
            Munition = null!
        }, mock.GameData.Items.Equipment);
    }

    [Fact]
    public void CanFindFile()
    {
        var mock = new MockData();
        Assert.True(mock.VFS.FileExists("plainzip.zip"));
    }

    [Fact]
    public void GatewayBootstrapSaveResolvesAndWritesEquipmentNicknames()
    {
        var gameData = ConstructMockData();
        var convex = new ConvexShapeCollection(x => throw new InvalidOperationException("Tried to open sur"));
        var server = new GameServer(gameData, convex);
        var itemHash = FLHash.CreateID("gun01");
        var sourceSave = SaveGame.FromString("bootstrap", $"[Player]\nname = Pilot\nequip = {itemHash}, internal, 1\ncargo = {itemHash}, 2\n");

        var character = NetCharacter.OpenSaveGame(server, sourceSave);
        var gatewaySave = SaveWriter.CreateSave(character, null, 0, DateTime.UtcNow, gameData,
            null, null, null);
        using var payload = new MemoryStream();
        IniWriter.WriteIni(payload, gatewaySave.ToIni());
        var restoredSave = SaveGame.FromString("gateway-bootstrap", System.Text.Encoding.UTF8.GetString(payload.ToArray()));

        Assert.Equal("gun01", restoredSave.Player!.Equip.Single().Item.String);
        Assert.Equal("gun01", restoredSave.Player.Cargo.Single().Item.String);
    }
}
