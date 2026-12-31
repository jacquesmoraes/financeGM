using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FamilyFinance.Application.Contracts;

namespace FamilyFinance.IntegrationTests;

public sealed class BackupLimitTests : IClassFixture<BackupLimitApiFactory>, IAsyncLifetime
{
    private readonly BackupLimitApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public BackupLimitTests(BackupLimitApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Restore_rejects_zip_above_the_configured_limit_and_keeps_last_backup()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        var created = await client.PostAsync("/api/backups", null);
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.IsSuccessStatusCode, createdBody);
        var backup = JsonSerializer.Deserialize<BackupDto>(createdBody, JsonOptions);
        Assert.NotNull(backup);
        Assert.True(backup!.SizeBytes <= 20_000_000);

        var oversized = new byte[20_000_001];
        using var restore = new MultipartFormDataContent();
        var file = new ByteArrayContent(oversized);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        restore.Add(file, "file", backup.FileName);
        restore.Add(new StringContent("true"), "confirm");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/backups/restore", restore)).StatusCode);

        var listed = await client.GetFromJsonAsync<List<BackupDto>>("/api/backups", JsonOptions);
        Assert.Contains(listed!, x => x.FileName == backup.FileName);
    }

    private async Task<HttpClient> AuthenticatedClientAsync(string email)
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana",
            email,
            "Senha123",
            "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
        return client;
    }
}

public sealed class BackupCreateLimitTests : IClassFixture<BackupCreateLimitApiFactory>, IAsyncLifetime
{
    private readonly BackupCreateLimitApiFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public BackupCreateLimitTests(BackupCreateLimitApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Create_refuses_zip_above_the_restorable_limit()
    {
        var client = await AuthenticatedClientAsync("ana@example.com");
        var created = await client.PostAsync("/api/backups", null);
        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);

        var listed = await client.GetFromJsonAsync<List<BackupDto>>("/api/backups", JsonOptions);
        Assert.Empty(listed!);
    }

    private async Task<HttpClient> AuthenticatedClientAsync(string email)
    {
        var client = _factory.CreateClient(new() { HandleCookies = true });
        var response = await client.PostAsJsonAsync("/api/setup/bootstrap", new BootstrapRequest(
            "Ana",
            email,
            "Senha123",
            "Família"), JsonOptions);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", session.Workspaces[0].Id.ToString());
        return client;
    }
}
