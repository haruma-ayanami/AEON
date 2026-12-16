using AEON.Application;
using AEON.Domain;
using Microsoft.EntityFrameworkCore;

namespace AEON.Infrastructure;

public sealed partial class AeonDb(DbContextOptions<AeonDb> options) : DbContext(options), IAeonDb
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<BlockchainNetwork> Networks => Set<BlockchainNetwork>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletAddress> Addresses => Set<WalletAddress>();
    public DbSet<ChainTransfer> Transfers => Set<ChainTransfer>();
    public DbSet<ChainTransaction> Transactions => Set<ChainTransaction>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasPostgresExtension("citext");
        var user = model.Entity<AppUser>();
        user.ToTable("app_user", "identity", t => t.HasCheckConstraint("ck_user_status",
            "status IN ('PENDING_VERIFICATION','ACTIVE','BLOCKED','DELETED')"));
        user.HasKey(x => x.UserId);
        user.Property(x => x.Email).HasColumnType("citext");
        user.Property(x => x.PasswordHash).HasMaxLength(255);
        user.Property(x => x.Nickname).HasMaxLength(32);
        user.Property(x => x.Status).HasMaxLength(32);
        user.Property(x => x.Version).IsConcurrencyToken();
        user.HasIndex(x => x.Email).IsUnique();
        user.HasIndex(x => x.Nickname).IsUnique();

        var session = model.Entity<UserSession>();
        session.ToTable("user_session", "identity");
        session.HasKey(x => x.SessionId);
        session.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        session.Property(x => x.RefreshTokenHash).HasColumnType("char(64)");
        session.Property(x => x.RevokeReason).HasMaxLength(32);
        session.Property(x => x.RevokedAt).IsConcurrencyToken();
        session.HasIndex(x => x.RefreshTokenHash).IsUnique();

        var network = model.Entity<BlockchainNetwork>();
        network.ToTable("blockchain_network", "catalog", t =>
            t.HasCheckConstraint("ck_network_chain", "(family = 'EVM') = (chain_id IS NOT NULL)"));
        network.HasKey(x => x.NetworkId);
        network.Property(x => x.NetworkId).ValueGeneratedNever();
        network.HasIndex(x => x.ChainId).IsUnique();
        network.HasIndex(x => x.Code).IsUnique();
        network.HasData(new BlockchainNetwork
        {
            NetworkId = 1, Code = "ETH_SEPOLIA", Name = "Ethereum Sepolia",
            Family = "EVM", ChainId = 11155111, IsTestnet = true, IsActive = true,
            ExplorerTxUrl = "https://sepolia.etherscan.io/tx/{hash}"
        });

        var asset = model.Entity<Asset>();
        asset.ToTable("asset", "catalog", t =>
        {
            t.HasCheckConstraint("ck_asset_decimals", "decimals BETWEEN 0 AND 18");
            t.HasCheckConstraint("ck_asset_contract", "(asset_type = 'NATIVE') = (contract_address IS NULL)");
        });
        asset.HasKey(x => x.AssetId);
        asset.Property(x => x.AssetId).ValueGeneratedNever();
        asset.HasOne(x => x.Network).WithMany().HasForeignKey(x => x.NetworkId).OnDelete(DeleteBehavior.Restrict);
        asset.HasIndex(x => new { x.NetworkId, x.Symbol }).IsUnique();
        asset.HasIndex(x => new { x.NetworkId, x.ContractAddress }).IsUnique();
        asset.HasIndex(x => x.NetworkId).IsUnique().HasFilter("asset_type = 'NATIVE'");
        asset.HasData(new Asset
        {
            AssetId = 1, NetworkId = 1, Name = "Ether", Symbol = "ETH",
            AssetType = "NATIVE", Decimals = 18, IsActive = true
        });
        network.HasData(
            new BlockchainNetwork { NetworkId = 2, Code = "POLYGON_AMOY", Name = "Polygon Amoy",
                Family = "EVM", ChainId = 80002, IsTestnet = true, IsActive = true,
                ExplorerTxUrl = "https://amoy.polygonscan.com/tx/{hash}" },
            new BlockchainNetwork { NetworkId = 3, Code = "BSC_TESTNET", Name = "BNB Smart Chain Testnet",
                Family = "EVM", ChainId = 97, IsTestnet = true, IsActive = true,
                ExplorerTxUrl = "https://testnet.bscscan.com/tx/{hash}" });
        asset.HasData(
            new Asset { AssetId = 2, NetworkId = 2, Name = "POL", Symbol = "POL", AssetType = "NATIVE",
                Decimals = 18, IsActive = true },
            new Asset { AssetId = 3, NetworkId = 3, Name = "BNB", Symbol = "BNB", AssetType = "NATIVE",
                Decimals = 18, IsActive = true });

        network.HasData(
            new BlockchainNetwork { NetworkId = 4, Code = "SOL_DEVNET", Name = "Solana Devnet",
                Family = "SOLANA", IsTestnet = true, IsActive = true,
                ExplorerTxUrl = "https://explorer.solana.com/tx/{hash}?cluster=devnet" },
            new BlockchainNetwork { NetworkId = 5, Code = "BTC_TESTNET", Name = "Bitcoin Testnet",
                Family = "BITCOIN", IsTestnet = true, IsActive = true,
                ExplorerTxUrl = "https://blockstream.info/testnet/tx/{hash}" });
        asset.HasData(
            new Asset { AssetId = 10001, NetworkId = 4, Name = "Solana", Symbol = "SOL", AssetType = "NATIVE",
                Decimals = 9, IsActive = true },
            new Asset { AssetId = 10002, NetworkId = 5, Name = "Bitcoin", Symbol = "BTC", AssetType = "NATIVE",
                Decimals = 8, IsActive = true });

        var wallet = model.Entity<Wallet>();
        wallet.ToTable("wallet", "chain", t =>
            t.HasCheckConstraint("ck_wallet_type", "purpose = 'USER' AND custody_type = 'NON_CUSTODIAL'"));
        wallet.HasKey(x => x.WalletId);
        wallet.Property(x => x.Label).HasMaxLength(100);
        wallet.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        wallet.HasOne(x => x.Network).WithMany().HasForeignKey(x => x.NetworkId).OnDelete(DeleteBehavior.Restrict);
        wallet.HasIndex(x => new { x.OwnerUserId, x.CreatedAt });
        model.MapChain();
        MapAccounts(model);
        MapMarket(model);
        MapNativeChains(model);
        MapPasskeys(model);
        MapTrading(model);
    }
}
