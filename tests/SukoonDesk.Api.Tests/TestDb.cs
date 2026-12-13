using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public sealed record SeedIds(
    Guid TenantId, Guid ProjectId, Guid CategoryId,
    Guid AdminId, Guid SupervisorId, Guid ManagerId, Guid ResidentId, Guid ResidentMemberId);

public sealed class TestDb : IDisposable
{
    public SqliteConnection Connection { get; }
    public AppDbContext Db { get; private set; }
    public SeedIds Seed { get; private set; } = null!;

    private TestDb()
    {
        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();
        Db = NewContext();
        Db.Database.EnsureCreated();
    }

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(Connection).Options);

    /// <summary>Fresh context on the same database (clears the change tracker view).</summary>
    public AppDbContext Reopen() { Db.Dispose(); Db = NewContext(); return Db; }

    public static async Task<TestDb> CreateAsync()
    {
        var t = new TestDb();
        await t.SeedAsync();
        return t;
    }

    private async Task SeedAsync()
    {
        await SeedData.EnsureSeededAsync(Db);
        var tenant = new Tenant { Name = "FECHS", Slug = "fechs" };
        Db.Tenants.Add(tenant);
        var project = new TenantProject { TenantId = tenant.Id, Name = "Jinnah Garden Phase I", Code = "JG-I" };
        Db.TenantProjects.Add(project);
        var category = SeedData.CreateDefaultCategories(tenant.Id)[0];
        Db.ComplaintCategories.Add(category);
        await SeedData.CreateTenantRolesAsync(Db, tenant.Id);
        await Db.SaveChangesAsync();
        var roles = await Db.TenantRoles.Where(x => x.TenantId == tenant.Id).ToDictionaryAsync(x => x.Name);

        TenantMembership Member(string name, string role)
        {
            var user = new ApplicationUser { UserName = $"{name}@test.local", Email = $"{name}@test.local", DisplayName = name };
            Db.Users.Add(user);
            var m = new TenantMembership { TenantId = tenant.Id, UserId = user.Id, Status = MembershipStatus.Active };
            Db.TenantMemberships.Add(m);
            Db.MembershipRoles.Add(new MembershipRole { MembershipId = m.Id, RoleId = roles[role].Id });
            return m;
        }

        var admin = Member("admin", "Society Administrator");
        var supervisor = Member("supervisor", "Supervisor");
        var manager = Member("manager", "Manager");
        var resident = Member("resident", "Resident");
        var publicMember = new PublicMember
        {
            TenantId = tenant.Id, MembershipId = resident.Id, Cnic = "3520212345671", FullName = "Resident One",
            Phone = "03001234567", WhatsAppNumber = "03001234567", Email = "resident@test.local",
            PlotNo = "12", StreetNo = "4", ProjectId = project.Id
        };
        Db.PublicMembers.Add(publicMember);
        await Db.SaveChangesAsync();
        Seed = new SeedIds(tenant.Id, project.Id, category.Id, admin.Id, supervisor.Id, manager.Id, resident.Id, publicMember.Id);
    }

    public Complaint NewComplaint(ComplaintStatus status = ComplaintStatus.Submitted, Guid? blockId = null, Guid? assignedTo = null) => new()
    {
        TenantId = Seed.TenantId, Number = $"CMP-T-{Guid.NewGuid():N}"[..16], Title = "Leaking pipe", Description = "Water leaking near gate",
        CategoryId = Seed.CategoryId, CreatedByMembershipId = Seed.ResidentId, Status = status, BlockId = blockId,
        AssignedToMembershipId = assignedTo, DueAt = DateTimeOffset.UtcNow.AddHours(24)
    };

    public void Dispose() { Db.Dispose(); Connection.Dispose(); }
}
