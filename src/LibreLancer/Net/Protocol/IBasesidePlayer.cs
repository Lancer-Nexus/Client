using System.Threading.Tasks;

namespace LibreLancer.Net.Protocol;

[RPCInterface]
public interface IBasesidePlayer
{
    Task<NetMarketQuoteV1?> ReadDynamicMarketQuoteV1(string item, int count, bool sell, int slotId);
    Task<bool> PurchaseGoodV1(string item, int count, NetMarketQuoteV1 quote);
    Task<bool> SellGoodV1(int id, int count, NetMarketQuoteV1 quote);
    Task<bool> PurchaseGood(string item, int count);
    Task<bool> SellGood(int id, int count);
    Task<ShipPackageInfo?> GetShipPackage(int package);
    Task<ShipPurchaseStatus> PurchaseShip(int package, MountId[] mountedPlayer, MountId[] mountedPackage, SellCount[] sellPlayer, SellCount[] sellPackage);
    Task<bool> Unmount(string hardpoint);
    Task<bool> Mount(int id);
}
