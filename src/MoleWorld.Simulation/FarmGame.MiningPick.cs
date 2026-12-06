namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int MiningPickId = 20101;
    public bool HasMiningPick => produce.ContainsKey(MiningPickId);

    public bool BuyMiningPick()
    {
        if (HasMiningPick) { Status = "已拥有特制矿工镐"; return false; }
        var item = Item(MiningPickId);
        if (OwnedCount(item.Field("req_id")) == 0) { Status = "先建好矿洞再购买特制矿工镐"; return false; }
        if (!Pay(item)) return false;
        produce.Add(MiningPickId,1);
        Revision++;
        Status = "特制矿工镐已收入仓库，进入矿区自动使用";
        return true;
    }
}
