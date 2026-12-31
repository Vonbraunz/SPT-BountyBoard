using Path = System.IO.Path;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;

namespace BountyBoard.Server;

// palach is the quest giver now. no barter offers, no sell tab. just a name, a face and a board of names.
[Injectable(InjectionType.Singleton)]
public class PalachTrader(
    ISptLogger<PalachTrader> logger,
    TradersTable tradersTable,
    LocaleTable localeTable,
    ImageRouter imageRouter,
    ConfigStore configStore
)
{
    public static readonly MongoId TraderId = new("6b0a17c0d849a3727ef24da1");

    public const string AvatarKey = "/files/trader/avatar/palach";
    public const string AvatarPath = "/files/trader/avatar/palach.png";

    public void Register()
    {
        if (tradersTable.ContainsKey(TraderId))
        {
            logger.Warning("[BountyBoard] palach is already in the trader table, skipping registration.");
            return;
        }

        var trader = new Trader
        {
            Base = new TraderBase
            {
                Id = TraderId,
                Name = "palach",
                Surname = "palach",
                Nickname = "palach",
                Location = string.Empty,
                Avatar = AvatarPath,
                BalanceRub = 0,
                BalanceDollar = 0,
                BalanceEuro = 0,
                UnlockedByDefault = true,
                Discount = 0,
                DiscountEnd = 0,
                BuyerUp = false,
                Currency = CurrencyType.RUB,
                GridHeight = 160,
                AvailableInRaid = false,
                CustomizationSeller = false,
                Medic = false,
                ProhibitedItemsSellModifier = 0,
                NextResupply = 0,
                LoyaltyLevels =
                [
                    new TraderLoyaltyLevel
                    {
                        MinLevel = 0,
                        MinSalesSum = 0,
                        MinStanding = 0,
                        BuyPriceCoefficient = 60,
                        RepairPriceCoefficient = 280,
                        InsurancePriceCoefficient = 21,
                        ExchangePriceCoefficient = 0,
                        HealPriceCoefficient = 0,
                    },
                ],
                ItemsBuy = new ItemBuyData { IdList = [], Category = [] },
                ItemsBuyProhibited = new ItemBuyData { IdList = [], Category = [] },
                ItemsSell = new Dictionary<string, ItemSellData>(),
                SellCategory = [],
                IsAvailableInPVE = true,
                IsCanTransferItems = false,
                IsCanTransferItemsFromPve = false,
                TransferableItems = new ItemBuyData { IdList = [], Category = [] },
                ProhibitedTransferableItems = new ItemBuyData { IdList = [], Category = [] },
            },
            Assort = new TraderAssort
            {
                Items = [],
                BarterScheme = [],
                LoyalLevelItems = [],
            },
            Dialogue = new Dictionary<string, List<string>?>(),
            QuestAssort = new Dictionary<string, Dictionary<MongoId, MongoId>>(),
            Suits = [],
            Services = [],
        };

        tradersTable[TraderId] = trader;

        AddLocales();
        RegisterAvatar();

        logger.Success("[BountyBoard] palach registered as quest giver.");
    }

    private void AddLocales()
    {
        var entries = new Dictionary<string, string>
        {
            [$"{TraderId} FullName"] = "Palach",
            [$"{TraderId} FirstName"] = "Palach",
            [$"{TraderId} Nickname"] = "Palach",
            [$"{TraderId} Location"] = "Tarkov",
            [$"{TraderId} Description"] = "A fixer who keeps a board of names and pays for proof.",
        };

        // the lazy loaded locale dicts rebuild on every read, so a transformer is the only write that sticks.
        foreach (var (_, lazyLoad) in localeTable.Global)
        {
            lazyLoad.AddTransformer(data =>
            {
                if (data is null)
                {
                    return data;
                }

                foreach (var (key, value) in entries)
                {
                    data[key] = value;
                }

                return data;
            });
        }
    }

    private void RegisterAvatar()
    {
        var png = Path.Combine(configStore.ModPath, "palach.png");
        if (!File.Exists(png))
        {
            logger.Info("[BountyBoard] palach.png not found, the trader will show without a custom avatar.");
            return;
        }

        imageRouter.AddRoute(AvatarKey, png);
    }
}
