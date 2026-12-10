using System.Text.Json;
using EsportsTraining.Application.Training;
using EsportsTraining.Domain.Training;
using EsportsTraining.Infrastructure.Training;
using Xunit;

namespace EsportsTraining.Integration.Tests.Training;

public sealed class ConfigurationCatalogTests
{
    [Fact]
    public void Multiple_files_and_versions_are_available_with_nested_snapshots()
    {
        using var directory = new CatalogDirectory();
        directory.Write("fixed.json", Catalog(Entry("fixed-v1")));
        directory.Write("new-versions.json", Catalog(
            Entry("fixed-v2", snapshot: """{"target":{"size":0.2},"positions":[1,2,3],"label":"玩家"}"""),
            Entry("fixed-count-v1", endConditionType: "TargetCount", value: 100),
            Entry("moving-v1", exerciseType: "MovingTarget"),
            Entry("reaction-v1", exerciseType: "ReactionTarget")));
        directory.Write("ignored.json.example", "broken");
        directory.Write("notes.md", "not JSON");
        Directory.CreateDirectory(Path.Combine(directory.Path, "examples"));
        File.WriteAllText(Path.Combine(directory.Path, "examples", "example.json"), "broken");
        var catalog = new ConfigurationCatalog(directory.Path);
        Assert.Equal(5, catalog.GetPublished().Count);
        var configuration = catalog.GetPublished(ExerciseType.FixedTarget, "fixed-v2");
        Assert.NotNull(configuration);
        using var snapshot = JsonDocument.Parse(configuration.SnapshotJson);
        Assert.Equal(0.2m, snapshot.RootElement.GetProperty("target").GetProperty("size").GetDecimal());
        Assert.Equal("玩家", snapshot.RootElement.GetProperty("label").GetString());
        Assert.Equal(EndConditionType.TargetCount,
            catalog.GetPublished(ExerciseType.FixedTarget, "fixed-count-v1")!.EndCondition.Type);
        Assert.Null(catalog.GetPublished(ExerciseType.MovingTarget, "fixed-v1"));
        Assert.Null(catalog.GetPublished(ExerciseType.FixedTarget, "FIXED-V1"));
    }

    [Fact]
    public void Disk_changes_take_effect_on_new_catalog_but_do_not_mutate_running_catalog()
    {
        using var directory = new CatalogDirectory();
        directory.Write("catalog.json", Catalog(Entry("v1", snapshot: """{"size":1}""")));
        var running = new ConfigurationCatalog(directory.Path);
        directory.Write("catalog.json", Catalog(Entry("v2", snapshot: """{"size":2}""")));
        var restarted = new ConfigurationCatalog(directory.Path);
        Assert.Equal("v1", Assert.Single(running.GetPublished()).Version);
        Assert.Equal("v2", Assert.Single(restarted.GetPublished()).Version);
        directory.Write("catalog.json", "broken");
        Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(directory.Path));
        Assert.Equal("v1", Assert.Single(running.GetPublished()).Version);
    }

    [Fact]
    public void Empty_catalog_is_explicit_while_missing_directory_or_files_are_errors()
    {
        using var directory = new CatalogDirectory();
        Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(Path.Combine(directory.Path, "missing")));
        Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(directory.Path));
        directory.Write("catalog.json", Catalog());
        Assert.Empty(new ConfigurationCatalog(directory.Path).GetPublished());
    }

    [Fact]
    public void Duplicate_versions_are_rejected_across_files_and_end_conditions()
    {
        using var directory = new CatalogDirectory();
        directory.Write("first.json", Catalog(Entry("v1")));
        directory.Write("second.json", Catalog(Entry("v1", endConditionType: "TargetCount", value: 100)));
        var exception = Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(directory.Path));
        Assert.Contains("second.json", exception.Message);
        Assert.Contains("Duplicate configuration version", exception.Message);
    }

    [Fact]
    public void Version_names_are_scoped_to_exercise()
    {
        using var directory = new CatalogDirectory();
        directory.Write("catalog.json", Catalog(Entry("v1"), Entry("v1", exerciseType: "MovingTarget")));
        Assert.Equal(2, new ConfigurationCatalog(directory.Path).GetPublished().Count);
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":2,\"configurations\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"configurations\":null}")]
    [InlineData("{\"schemaVersion\":1,\"configurations\":[null]}")]
    [InlineData("{\"schemaVersion\":1,\"configurations\":[],\"unknown\":1}")]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1,\"configurations\":[]}")]
    public void Invalid_catalogs_fail_with_source_filename(string json)
    {
        using var directory = new CatalogDirectory();
        directory.Write("bad.json", json);
        Assert.Contains("bad.json", Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(directory.Path)).Message);
    }

    [Theory]
    [InlineData("{\"exerciseType\":\"FixedTarget\"}")]
    [InlineData("{\"exerciseType\":\"FixedTarget\",\"version\":\"v1\",\"endConditionType\":\"Countdown\",\"value\":60,\"snapshot\":{},\"extra\":1}")]
    public void Missing_or_unknown_entry_properties_are_rejected(string entry)
    {
        using var directory = new CatalogDirectory();
        directory.Write("bad.json", Catalog(entry));
        Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(directory.Path));
    }

    [Theory]
    [InlineData("1", "Countdown", 60, "v1", "{}")]
    [InlineData("fixedtarget", "Countdown", 60, "v1", "{}")]
    [InlineData("Other", "Countdown", 60, "v1", "{}")]
    [InlineData("FixedTarget", "1", 60, "v1", "{}")]
    [InlineData("FixedTarget", "Unlimited", 60, "v1", "{}")]
    [InlineData("FixedTarget", "Countdown", 29, "v1", "{}")]
    [InlineData("FixedTarget", "Countdown", 301, "v1", "{}")]
    [InlineData("FixedTarget", "TargetCount", 19, "v1", "{}")]
    [InlineData("FixedTarget", "TargetCount", 1001, "v1", "{}")]
    [InlineData("FixedTarget", "Countdown", 60, "", "{}")]
    [InlineData("FixedTarget", "Countdown", 60, " v1", "{}")]
    [InlineData("FixedTarget", "Countdown", 60, "v1", "[]")]
    [InlineData("FixedTarget", "Countdown", 60, "v1", "null")]
    [InlineData("FixedTarget", "Countdown", 60, "v1", "{\"size\":1,\"size\":2}")]
    [InlineData("FixedTarget", "Countdown", 60, "v1", "{\"nested\":[{\"size\":1,\"size\":2}]}")]
    public void Invalid_entry_values_are_rejected(string exerciseType, string endConditionType, int value, string version, string snapshot)
    {
        using var directory = new CatalogDirectory();
        directory.Write("bad.json", Catalog(Entry(version, exerciseType, endConditionType, value, snapshot)));
        Assert.Throws<InvalidOperationException>(() => new ConfigurationCatalog(directory.Path));
    }

    [Theory]
    [InlineData("Countdown", 30)]
    [InlineData("Countdown", 300)]
    [InlineData("TargetCount", 20)]
    [InlineData("TargetCount", 1000)]
    public void End_condition_boundaries_are_accepted(string endConditionType, int value)
    {
        using var directory = new CatalogDirectory();
        directory.Write("catalog.json", Catalog(Entry("v1", endConditionType: endConditionType, value: value)));
        Assert.Equal(value, Assert.Single(new ConfigurationCatalog(directory.Path).GetPublished()).EndCondition.Value);
    }

    [Fact]
    public async Task Session_keeps_its_snapshot_after_catalog_replacement_and_custom_parameters_remain_local()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var account = await new EsportsTraining.Infrastructure.Accounts.PostgreSqlAccountRepository(database.DataSource)
            .ResolveAsync(new EsportsTraining.Domain.Accounts.ExternalIdentity("config-test", "user"), CancellationToken.None);
        using var directory = new CatalogDirectory();
        directory.Write("catalog.json", Catalog(Entry("v1", endConditionType: "TargetCount", value: 20,
            snapshot: """{"size":1,"nested":{"x":2}}""")));
        var repository = new PostgreSqlTrainingSessionRepository(database.DataSource);
        var service = new TrainingSessionService(new ConfigurationCatalog(directory.Path), repository, TimeProvider.System);
        var standard = await service.CreateAsync(account.AccountId, new CreateTrainingSessionCommand(
            Guid.NewGuid(), "FixedTarget", "TargetCount", 20, "v1", """{"nested":{"x":2},"size":1}"""), CancellationToken.None);
        var custom = await service.CreateAsync(account.AccountId, new CreateTrainingSessionCommand(
            Guid.NewGuid(), "FixedTarget", "TargetCount", 20, "v1", """{"size":2}"""), CancellationToken.None);
        Assert.NotNull(standard);
        Assert.NotNull(custom);
        var standardSession = standard?.Session ?? throw new InvalidOperationException("Published configuration was not created.");
        var customSession = custom?.Session ?? throw new InvalidOperationException("Custom configuration was not created.");
        directory.Write("catalog.json", Catalog(Entry("v2", endConditionType: "TargetCount", value: 20, snapshot: """{"size":3}""")));
        var restarted = new TrainingSessionService(new ConfigurationCatalog(directory.Path), repository, TimeProvider.System);
        Assert.Null(await restarted.CreateAsync(account.AccountId, new CreateTrainingSessionCommand(
            Guid.NewGuid(), "FixedTarget", "TargetCount", 20, "v1", null), CancellationToken.None));
        foreach (var created in new[] { standardSession, customSession })
        {
            var result = new TrainingResult(created.CreatedAtUtc, created.CreatedAtUtc,
                new TrainingMetrics(20, 0, 0), false);
            var connected = new ConnectivityLogEvent(Guid.NewGuid(), 0, ConnectivityState.Connected, 0, created.CreatedAtUtc);
            await restarted.AppendConnectivityEventsAsync(created.SessionId, account.AccountId, new[] { connected }, CancellationToken.None);
            var completed = await restarted.CompleteAsync(created.SessionId, account.AccountId, result, true,
                TrainingSessionService.ComputeResultFingerprint(created.SessionId, account.AccountId, result, true), CancellationToken.None);
            Assert.Equal(CompleteSessionStatus.Completed, completed.Status);
            Assert.Equal(created == standardSession ? "GlobalEligible" : "LocalOnly", completed.Session!.RankingScope);
            Assert.Equal("v1", completed.Session.ConfigurationVersion);
            using var snapshot = JsonDocument.Parse(completed.Session.ConfigurationSnapshotJson);
            Assert.Equal(created == standardSession ? 1 : 2, snapshot.RootElement.GetProperty("size").GetInt32());
        }
    }

    private static string Catalog(params string[] entries) =>
        "{\"schemaVersion\":1,\"configurations\":[" + string.Join(",", entries) + "]}";

    private static string Entry(string version, string exerciseType = "FixedTarget", string endConditionType = "Countdown",
        int value = 60, string snapshot = "{}") =>
        "{\"exerciseType\":" + JsonSerializer.Serialize(exerciseType) + ",\"version\":" + JsonSerializer.Serialize(version) +
        ",\"endConditionType\":" + JsonSerializer.Serialize(endConditionType) + ",\"value\":" + value + ",\"snapshot\":" + snapshot + "}";

    private sealed class CatalogDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("esports-catalog-test-");
        public string Path => _directory.FullName;
        public void Write(string filename, string contents) => File.WriteAllText(System.IO.Path.Combine(Path, filename), contents);
        public void Dispose() => _directory.Delete(recursive: true);
    }
}
