using Microsoft.EntityFrameworkCore;
using PriceListTool.Models;

namespace PriceListTool.Data;

public class PriceListContext : DbContext
{
    private readonly string _dbPath;

    /// <summary>DB에 실제 변경이 저장될 때마다 발생 (저장 안 된 변경 표시용)</summary>
    public static event Action? DataChanged;

    public PriceListContext(string dbPath)
    {
        _dbPath = dbPath;
    }

    public DbSet<DescriptionBlock> DescriptionBlocks => Set<DescriptionBlock>();
    public DbSet<Part> Parts => Set<Part>();
    public DbSet<PartDescriptionLink> PartDescriptionLinks => Set<PartDescriptionLink>();
    public DbSet<EquipmentGroup> EquipmentGroups => Set<EquipmentGroup>();
    public DbSet<Equipment> Equipments => Set<Equipment>();
    public DbSet<PartEquipmentLink> PartEquipmentLinks => Set<PartEquipmentLink>();
    public DbSet<CantileverPartExt> CantileverPartExts => Set<CantileverPartExt>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteLine> QuoteLines => Set<QuoteLine>();
    public DbSet<ChangeLogEntry> ChangeLogEntries => Set<ChangeLogEntry>();
	
	public DbSet<PriceYear> PriceYears => Set<PriceYear>();
    public DbSet<FxRate> FxRates => Set<FxRate>();
    public DbSet<MarginRule> MarginRules => Set<MarginRule>();
    public DbSet<PartPrice> PartPrices => Set<PartPrice>();
    public DbSet<PartEquipmentPrice> PartEquipmentPrices => Set<PartEquipmentPrice>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var n = base.SaveChanges(acceptAllChangesOnSuccess);
        if (n > 0) DataChanged?.Invoke();
        return n;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var n = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (n > 0) DataChanged?.Invoke();
        return n;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite($"Data Source={_dbPath}");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DescriptionBlock>(e =>
        {
            e.ToTable("DescriptionBlock");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.SourceSheet).HasColumnName("SourceSheet");
            e.Property(x => x.OrigGroup).HasColumnName("OrigGroup");
            e.Property(x => x.OrigRow).HasColumnName("OrigRow");
            e.Property(x => x.ItemLabel).HasColumnName("ItemLabel");
            e.Property(x => x.RawText).HasColumnName("RawText");
        });

        modelBuilder.Entity<Part>(e =>
        {
            e.ToTable("Part");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.PartKind).HasColumnName("PartKind");
            e.Property(x => x.PartNo).HasColumnName("PartNo");
            e.Property(x => x.PartName).HasColumnName("PartName");
            e.Property(x => x.Category).HasColumnName("Category");
            e.Property(x => x.OrigPnRow).HasColumnName("OrigPnRow");
            e.Property(x => x.OrigSheet).HasColumnName("OrigSheet");
            e.Property(x => x.PartNoIsCurrencyDependent).HasColumnName("PartNoIsCurrencyDependent");
            e.Property(x => x.PartNameIsCurrencyDependent).HasColumnName("PartNameIsCurrencyDependent");
            e.Property(x => x.PartNoFormulaNote).HasColumnName("PartNoFormulaNote");
            e.Property(x => x.PartNameFormulaNote).HasColumnName("PartNameFormulaNote");
            e.Property(x => x.GroupId).HasColumnName("GroupId");
            e.Property(x => x.TitleColorKind).HasColumnName("TitleColorKind");

            e.HasOne(x => x.CantileverExt)
                .WithOne()
                .HasForeignKey<CantileverPartExt>(x => x.PartId);
        });

        modelBuilder.Entity<PartDescriptionLink>(e =>
        {
            e.ToTable("PartDescriptionLink");
            e.HasKey(x => new { x.PartId, x.SortOrder });
            e.Property(x => x.PartId).HasColumnName("PartId");
            e.Property(x => x.BlockId).HasColumnName("BlockId");
            e.Property(x => x.SortOrder).HasColumnName("SortOrder");

            e.HasOne(x => x.Part).WithMany(p => p.DescriptionLinks).HasForeignKey(x => x.PartId);
            e.HasOne(x => x.Block).WithMany(b => b.Links).HasForeignKey(x => x.BlockId);
        });

        modelBuilder.Entity<EquipmentGroup>(e =>
        {
            e.ToTable("EquipmentGroup");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasColumnName("Name");
            e.Property(x => x.SortOrder).HasColumnName("SortOrder");
            e.Property(x => x.GroupType).HasColumnName("GroupType");
        });

        modelBuilder.Entity<Equipment>(e =>
        {
            e.ToTable("Equipment");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.Name).HasColumnName("Name");
            e.Property(x => x.SortOrder).HasColumnName("SortOrder");
            e.Property(x => x.GroupId).HasColumnName("GroupId");
        });

        modelBuilder.Entity<PartEquipmentLink>(e =>
        {
            e.ToTable("PartEquipmentLink");
            e.HasKey(x => new { x.PartId, x.EquipmentId });
            e.Property(x => x.PartId).HasColumnName("PartId");
            e.Property(x => x.EquipmentId).HasColumnName("EquipmentId");
            e.Property(x => x.CategoryLabel).HasColumnName("CategoryLabel");
            e.Property(x => x.SelectionCode).HasColumnName("SelectionCode");
            e.Property(x => x.SortOrder).HasColumnName("SortOrder");

            e.HasOne(x => x.Part).WithMany(p => p.EquipmentLinks).HasForeignKey(x => x.PartId);
            e.HasOne(x => x.Equipment).WithMany(eq => eq.PartLinks).HasForeignKey(x => x.EquipmentId);
        });

        modelBuilder.Entity<CantileverPartExt>(e =>
        {
            e.ToTable("CantileverPartExt");
            e.HasKey(x => x.PartId);
            e.Property(x => x.PartId).HasColumnName("PartId");
            e.Property(x => x.CategoryNo).HasColumnName("CategoryNo");
            e.Property(x => x.Type).HasColumnName("Type");
            e.Property(x => x.Glue).HasColumnName("Glue");
            e.Property(x => x.ProbeQty).HasColumnName("ProbeQty");
        });

        modelBuilder.Entity<Quote>(e =>
        {
            e.ToTable("Quote");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.EquipmentId).HasColumnName("EquipmentId");
            e.Property(x => x.Customer).HasColumnName("Customer");
            e.Property(x => x.QuoteNo).HasColumnName("QuoteNo");
            e.Property(x => x.QuoteDate).HasColumnName("QuoteDate");
            e.Property(x => x.RegNo).HasColumnName("RegNo");

            e.HasOne(x => x.Equipment).WithMany().HasForeignKey(x => x.EquipmentId);
        });

        modelBuilder.Entity<QuoteLine>(e =>
        {
            e.ToTable("QuoteLine");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.QuoteId).HasColumnName("QuoteId");
            e.Property(x => x.PartId).HasColumnName("PartId");
            e.Property(x => x.Qty).HasColumnName("Qty");
            e.Property(x => x.SortOrder).HasColumnName("SortOrder");

            e.HasOne(x => x.Part).WithMany().HasForeignKey(x => x.PartId);
            e.HasOne<Quote>().WithMany(q => q.Lines).HasForeignKey(x => x.QuoteId);
        });

        modelBuilder.Entity<ChangeLogEntry>(e =>
        {
            e.ToTable("ChangeLog");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("Id").ValueGeneratedOnAdd();
            e.Property(x => x.EntityType).HasColumnName("EntityType");
            e.Property(x => x.EntityKey).HasColumnName("EntityKey");
            e.Property(x => x.FieldName).HasColumnName("FieldName");
            e.Property(x => x.OldValue).HasColumnName("OldValue");
            e.Property(x => x.NewValue).HasColumnName("NewValue");
            e.Property(x => x.ChangedAt).HasColumnName("ChangedAt");
        });
		
		modelBuilder.Entity<PriceYear>(e =>
        {
            e.ToTable("PriceYear");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
        });

        modelBuilder.Entity<FxRate>(e =>
        {
            e.ToTable("FxRate");
            e.HasKey(x => new { x.YearId, x.Currency, x.Purpose });
        });

        modelBuilder.Entity<MarginRule>(e =>
        {
            e.ToTable("MarginRule");
            e.HasKey(x => new { x.YearId, x.Domain, x.TitleColorKind });
        });

        modelBuilder.Entity<PartPrice>(e =>
        {
            e.ToTable("PartPrice");
            e.HasKey(x => new { x.PartId, x.YearId });
        });

        modelBuilder.Entity<PartEquipmentPrice>(e =>
        {
            e.ToTable("PartEquipmentPrice");
            e.HasKey(x => new { x.PartId, x.EquipmentId, x.YearId });
        });
    }
}
