using System.IdentityModel.Tokens.Jwt;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace RedlineApi.Tests;

public class CompareApiTests : IClassFixture<RedlineApiFactory>
{
    private const string JwtSecret = RedlineApiFactory.JwtSecret;
    private readonly HttpClient _client;

    public CompareApiTests(RedlineApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public void Kubernetes_deployment_injects_jwt_secret()
    {
        var deployment = File.ReadAllText(Path.Combine(FindRepoRoot(), "k8s", "deployment.yaml"));
        Assert.Contains("name: Jwt__Secret", deployment);
        Assert.Contains("name: jwt-secrets", deployment);
        Assert.Contains("key: jwt-secret", deployment);
    }

    [Fact]
    public void Project_references_Docxodus_6_4_0()
    {
        var csproj = File.ReadAllText(Path.Combine(FindRepoRoot(), "RedlineApi.csproj"));
        Assert.Contains("Include=\"Docxodus\" Version=\"6.4.0\"", csproj);
        Assert.DoesNotContain("Include=\"Docxodus\" Version=\"17.", csproj);
    }

    [Fact]
    public void Project_references_OpenApi_package_that_avoids_GHSA_v5pm_xwqc_g5wc()
    {
        var csproj = File.ReadAllText(Path.Combine(FindRepoRoot(), "RedlineApi.csproj"));
        Assert.Contains("Include=\"Microsoft.AspNetCore.OpenApi\" Version=\"10.0.16\"", csproj);
        Assert.DoesNotContain("Include=\"Microsoft.AspNetCore.OpenApi\" Version=\"10.0.2\"", csproj);
    }

    [Fact]
    public async Task Health_is_anonymous_and_reports_healthy()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("healthy", body);
    }

    [Fact]
    public async Task Compare_requires_jwt()
    {
        using var content = CreateCompareContent();
        var response = await _client.PostAsync("/api/compare", content);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Compare_rejects_non_docx_uploads()
    {
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent("not a docx"u8.ToArray()), "Original", "notes.txt");
        content.Add(CreateDocxPart("modified.docx"), "Modified", "modified.docx");

        using var request = Authorized("/api/compare", content);
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Compare_returns_redlined_docx_with_tracked_changes()
    {
        using var content = CreateCompareContent();
        using var request = Authorized("/api/compare", content);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            response.Content.Headers.ContentType?.MediaType);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 0);

        var documentXml = ReadDocumentXml(bytes);
        Assert.Contains("w:ins", documentXml);
        Assert.Contains("w:del", documentXml);
        Assert.DoesNotContain("moveFrom", documentXml);
        Assert.DoesNotContain("moveTo", documentXml);
    }

    [Fact]
    public async Task Compare_with_optional_settings_still_simplifies_move_markup()
    {
        using var content = CreateCompareContent();
        content.Add(new StringContent("0.15"), "DetailThreshold");
        content.Add(new StringContent("true"), "CaseInsensitive");
        using var request = Authorized("/api/compare", content);
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var documentXml = ReadDocumentXml(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("w:ins", documentXml);
        Assert.Contains("w:del", documentXml);
        Assert.DoesNotContain("moveFrom", documentXml);
        Assert.DoesNotContain("moveTo", documentXml);
    }

    private static MultipartFormDataContent CreateCompareContent()
    {
        var content = new MultipartFormDataContent();
        content.Add(CreateDocxPart("original.docx"), "Original", "original.docx");
        content.Add(CreateDocxPart("modified.docx"), "Modified", "modified.docx");
        content.Add(new StringContent("Test Author"), "Author");
        return content;
    }

    private static ByteArrayContent CreateDocxPart(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", fileName);
        var part = new ByteArrayContent(File.ReadAllBytes(path));
        part.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        return part;
    }

    private static HttpRequestMessage Authorized(string url, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateJwt());
        return request;
    }

    private static string CreateJwt()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtSecret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            claims: [new Claim(JwtRegisteredClaimNames.Sub, "test-user")],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string ReadDocumentXml(byte[] docxBytes)
    {
        using var stream = new MemoryStream(docxBytes);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml");
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry.Open());
        var xml = reader.ReadToEnd();
        _ = XDocument.Parse(xml);
        return xml;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "RedlineApi.csproj")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate RedlineApi.csproj from test output.");
    }
}

public sealed class RedlineApiFactory : WebApplicationFactory<Program>
{
    public const string JwtSecret = "test-secret-key-at-least-32-characters!!";

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting("Jwt:Secret", JwtSecret);
        builder.UseSetting("environment", "Development");
    }
}
