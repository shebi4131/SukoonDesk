using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Endpoints;

namespace SukoonDesk.Api.Tests;

public class BlockTests
{
    private static BlockRequest Req(TestDb t, Guid? supervisor, string code = "A") =>
        new(t.Seed.ProjectId, $"Block {code}", code, supervisor, true, 1);

    [Fact]
    public async Task Block_supervisor_must_receive_assignments()
    {
        using var t = await TestDb.CreateAsync();
        Assert.NotNull(await BlockService.ValidateAsync(t.Db, t.Seed.TenantId, Req(t, t.Seed.ResidentId), null));
        Assert.Null(await BlockService.ValidateAsync(t.Db, t.Seed.TenantId, Req(t, t.Seed.SupervisorId), null));
        Assert.Null(await BlockService.ValidateAsync(t.Db, t.Seed.TenantId, Req(t, null), null));
    }

    [Fact]
    public async Task Block_code_unique_per_project()
    {
        using var t = await TestDb.CreateAsync();
        var created = await BlockService.CreateAsync(t.Db, t.Seed.TenantId, Req(t, null));
        Assert.Null(created.Error);
        Assert.Contains("already", (await BlockService.CreateAsync(t.Db, t.Seed.TenantId, Req(t, null))).Error);
        Assert.Null(await BlockService.ValidateAsync(t.Db, t.Seed.TenantId, Req(t, null), created.Block!.Id));
    }

    [Fact]
    public async Task Block_project_must_belong_to_tenant()
    {
        using var t = await TestDb.CreateAsync();
        var request = Req(t, null) with { ProjectId = Guid.NewGuid() };
        Assert.NotNull(await BlockService.ValidateAsync(t.Db, t.Seed.TenantId, request, null));
    }

    [Fact]
    public async Task Delete_block_with_complaints_conflicts()
    {
        using var t = await TestDb.CreateAsync();
        var block = (await BlockService.CreateAsync(t.Db, t.Seed.TenantId, Req(t, null))).Block!;
        t.Db.Complaints.Add(t.NewComplaint(blockId: block.Id));
        await t.Db.SaveChangesAsync();
        Assert.Equal(BlockDeleteOutcome.InUse, await BlockService.DeleteAsync(t.Db, t.Seed.TenantId, block.Id));
        var empty = (await BlockService.CreateAsync(t.Db, t.Seed.TenantId, Req(t, null, "B"))).Block!;
        Assert.Equal(BlockDeleteOutcome.Deleted, await BlockService.DeleteAsync(t.Db, t.Seed.TenantId, empty.Id));
    }

    [Fact]
    public async Task Register_requires_block_in_project()
    {
        using var t = await TestDb.CreateAsync();
        var block = (await BlockService.CreateAsync(t.Db, t.Seed.TenantId, Req(t, null))).Block!;
        var otherProject = new TenantProject { TenantId = t.Seed.TenantId, Name = "JG II", Code = "JG-II" };
        t.Db.TenantProjects.Add(otherProject);
        await t.Db.SaveChangesAsync();
        Assert.Null(await BlockService.FindForRegistrationAsync(t.Db, t.Seed.TenantId, otherProject.Id, block.Id));
        Assert.Null(await BlockService.FindForRegistrationAsync(t.Db, t.Seed.TenantId, t.Seed.ProjectId, null));
        Assert.Equal(block.Id, (await BlockService.FindForRegistrationAsync(t.Db, t.Seed.TenantId, t.Seed.ProjectId, block.Id))!.Id);
    }

    [Fact]
    public async Task Public_settings_expose_single_society_slug_and_policy()
    {
        using var t = await TestDb.CreateAsync();
        await SukoonDesk.Api.Infrastructure.SeedData.EnsureTenantComplaintSettingsAsync(t.Db);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["SingleSociety:Slug"] = "FECHS" }).Build();

        var result = await PublicConfig.BuildAsync(t.Db, config, null);

        Assert.Equal("fechs", result.SingleSocietySlug);
        Assert.Equal("FECHS", result.SocietyName);
        Assert.Equal(9, result.ComplaintPolicy.Length);

        var multi = await PublicConfig.BuildAsync(t.Db, new ConfigurationBuilder().Build(), null);
        Assert.Null(multi.SingleSocietySlug);
        Assert.Empty(multi.ComplaintPolicy);
        Assert.Equal(9, (await PublicConfig.BuildAsync(t.Db, new ConfigurationBuilder().Build(), "fechs")).ComplaintPolicy.Length);
        var bilingual = await PublicConfig.BuildAsync(t.Db, new ConfigurationBuilder().Build(), "fechs");
        Assert.Equal(bilingual.ComplaintPolicy.Length, bilingual.ComplaintPolicyUrdu.Length);
        Assert.Equal(SukoonDesk.Api.Infrastructure.SeedData.DefaultComplaintPolicy.Length, SukoonDesk.Api.Infrastructure.SeedData.DefaultComplaintPolicyUrdu.Length);
    }
}
