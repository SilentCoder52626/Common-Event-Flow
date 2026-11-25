using EventFlow.Application.Media;
using EventFlow.Infrastructure.Media;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Media;

public class ImageInspectorTests
{
    public static TheoryData<string, byte[], ImageFormat> Supported() => new()
    {
        { "PNG", TestImages.Png(1200, 630), ImageFormat.Png },
        { "baseline JPEG", TestImages.Jpeg(1200, 630), ImageFormat.Jpeg },
        { "progressive JPEG", TestImages.Jpeg(1200, 630, sofMarker: 0xC2), ImageFormat.Jpeg },
        { "WebP extended", TestImages.WebPExtended(1200, 630), ImageFormat.WebP },
        { "WebP lossless", TestImages.WebPLossless(1200, 630), ImageFormat.WebP },
        { "WebP lossy", TestImages.WebPLossy(1200, 630), ImageFormat.WebP },
    };

    [Theory]
    [MemberData(nameof(Supported))]
    public void Supported_formats_are_recognised_with_their_dimensions(string _, byte[] data, ImageFormat format)
    {
        var info = ImageInspector.Inspect(data);

        info.Should().Be(new ImageInfo(format, 1200, 630));
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>")]
    [InlineData("<!DOCTYPE html><html><script>alert(1)</script></html>")]
    [InlineData("GIF89a\u0001\u0000\u0001\u0000")]
    [InlineData("just some text pretending to be a picture")]
    [InlineData("")]
    public void Anything_else_is_refused_whatever_its_name(string content)
        => ImageInspector.Inspect(TestImages.Text(content)).Should().BeNull();

    [Fact]
    public void Truncated_or_malformed_headers_are_refused()
    {
        ImageInspector.Inspect(TestImages.Png().AsSpan()[..20]).Should().BeNull();
        ImageInspector.Inspect(TestImages.Png(0, 630)).Should().BeNull();

        var jpegWithoutFrame = new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x08, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        ImageInspector.Inspect(jpegWithoutFrame).Should().BeNull("image data before any frame header is malformed");

        var badLossless = TestImages.WebPLossless();
        badLossless[20] = 0x00;
        ImageInspector.Inspect(badLossless).Should().BeNull();
    }

    [Fact]
    public void A_png_extension_does_not_matter_only_content_does()
    {
        var jpegNamedPng = TestImages.Jpeg();
        ImageInspector.Inspect(jpegNamedPng)!.Format.Should().Be(ImageFormat.Jpeg);
    }
}
