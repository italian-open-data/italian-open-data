using System.Net.Http.Headers;
using System.Text;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class HttpTextTests
{
    [Theory]
    [InlineData("windows-1252")]
    [InlineData("\"Windows-1252\"")]
    [InlineData("iso-8859-15")]
    public async Task Latin_charsets_net_does_not_carry_are_read_as_latin1(string charset)
    {
        using var content = new ByteArrayContent([(byte)'c', (byte)'i', (byte)'t', (byte)'t', 0xE0]);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = charset };
        Assert.Equal("città", await HttpText.ReadAsync(content, CancellationToken.None));
    }

    [Fact]
    public async Task Unknown_or_missing_charsets_are_read_as_utf8()
    {
        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes("Disallow: /città"));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = "nonsense-42" };
        Assert.Equal("Disallow: /città", await HttpText.ReadAsync(content, CancellationToken.None));
        Assert.Same(Encoding.UTF8, HttpText.EncodingOf(null));
    }
}
