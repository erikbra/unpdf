using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Playwright;
using PdfBox.Net.COS;
using PdfBox.Net.FontBox.CFF;
using PdfBox.Net.FontBox.TTF;
using PdfBox.Net.Html;
using PdfBox.Net.Layout;
using PdfBox.Net.PDModel;
using PdfBox.Net.PDModel.Common;
using PdfBox.Net.PDModel.Common.Function;
using PdfBox.Net.PDModel.Font;
using PdfBox.Net.PDModel.Graphics;
using PdfBox.Net.PDModel.Graphics.Color;
using PdfBox.Net.PDModel.Graphics.Form;
using PdfBox.Net.PDModel.Graphics.Image;
using PdfBox.Net.PDModel.Graphics.Shading;
using PdfBox.Net.PDModel.Graphics.State;
using PdfBox.Net.PDModel.Interactive.Action;
using PdfBox.Net.PDModel.Interactive.Annotation;
using PdfBox.Net.PDModel.Interactive.Form;
using PdfBox.Net.PDModel.Resources;
using PdfBox.Net.Rendering;
using PdfBox.Net.Util;

namespace PdfBox.Net.Html.Tests;

public class PdfHtmlConverterTest
{
    [Fact]
    public void Convert_DeviceCmykWhiteOverprintModeOne_DoesNotPaintFill()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDExtendedGraphicsState overprintModeZero = new();
        overprintModeZero.SetNonStrokingOverprintControl(true);
        overprintModeZero.SetOverprintMode(0);
        PDExtendedGraphicsState overprintModeOne = new();
        overprintModeOne.SetNonStrokingOverprintControl(true);
        overprintModeOne.SetOverprintMode(1);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(0f, 0f, 0f, 0f);
            content.AddRect(10, 10, 10, 10);
            content.Fill();
            content.SetGraphicsStateParameters(overprintModeZero);
            content.AddRect(30, 10, 10, 10);
            content.Fill();
            content.SetGraphicsStateParameters(overprintModeOne);
            content.AddRect(50, 10, 10, 10);
            content.Fill();
        }

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        IReadOnlyList<PdfLayoutPath> paths = Assert.Single(layout.Pages).Paths;
        Assert.Equal(3, paths.Count);
        Assert.True(paths[0].IsFilled);
        Assert.True(paths[1].IsFilled);
        Assert.False(paths[2].IsFilled);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement[] vectorPaths = dom.Descendants()
            .Where(element => element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null)
            .ToArray();
        Assert.Equal("#FFFFFF", vectorPaths[0].Attribute("fill")?.Value);
        Assert.Equal("#FFFFFF", vectorPaths[1].Attribute("fill")?.Value);
        Assert.Equal("none", vectorPaths[2].Attribute("fill")?.Value);
    }

    [Fact]
    public void Convert_ZeroTintSeparationOverprintModeOne_DoesNotPaintFill()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDSeparation spotWhite = new(
            "Spot White",
            PDDeviceCMYK.Instance,
            CreateType4Function("{ pop 0 0 0 0 }", 1, 4));
        PDExtendedGraphicsState overprintModeZero = new();
        overprintModeZero.SetNonStrokingOverprintControl(true);
        overprintModeZero.SetOverprintMode(0);
        PDExtendedGraphicsState overprintModeOne = new();
        overprintModeOne.SetNonStrokingOverprintControl(true);
        overprintModeOne.SetOverprintMode(1);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(new PDColor([0f], spotWhite));
            content.AddRect(10, 10, 10, 10);
            content.Fill();
            content.SetGraphicsStateParameters(overprintModeZero);
            content.AddRect(30, 10, 10, 10);
            content.Fill();
            content.SetGraphicsStateParameters(overprintModeOne);
            content.AddRect(50, 10, 10, 10);
            content.Fill();
        }

        PdfLayoutPath[] paths = Assert.Single(PdfLayoutExtractor.Extract(document).Pages).Paths.ToArray();
        Assert.Equal(3, paths.Length);
        Assert.True(paths[0].IsFilled);
        Assert.True(paths[1].IsFilled);
        Assert.False(paths[2].IsFilled);

        XElement[] vectorPaths = ParseHtml(PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document)).Html)
            .Descendants()
            .Where(element => element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null)
            .ToArray();
        Assert.Equal("none", vectorPaths[2].Attribute("fill")?.Value);
    }

    [Fact]
    public void Convert_DeviceCmykOverprintModeOne_ComposesRepeatedOpaquePathComponents()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDExtendedGraphicsState overprintModeOne = new();
        overprintModeOne.SetNonStrokingOverprintControl(true);
        overprintModeOne.SetOverprintMode(1);
        PDExtendedGraphicsState normalPaint = new();
        normalPaint.SetNonStrokingOverprintControl(false);
        normalPaint.SetOverprintMode(0);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(0.9f, 0.1f, 0.1f, 0.5f);
            content.AddRect(10, 10, 30, 30);
            content.Fill();

            content.SetNonStrokingColor(0.9f, 0.1f, 0.9f, 0f);
            content.AddRect(15, 15, 10, 10);
            content.Fill();
            content.AddRect(15.002f, 15.002f, 10, 10);
            content.Fill();

            content.SetGraphicsStateParameters(overprintModeOne);
            content.SetNonStrokingColor(0f, 0f, 0.1f, 0.5f);
            content.AddRect(15, 15, 10, 10);
            content.Fill();
            content.AddRect(15.002f, 15.002f, 10, 10);
            content.Fill();

            content.SetGraphicsStateParameters(normalPaint);
            content.SetNonStrokingColor(0.9f, 0.1f, 0.9f, 0f);
            content.AddRect(70, 15, 10, 10);
            content.Fill();

            content.SetGraphicsStateParameters(overprintModeOne);
            content.SetNonStrokingColor(0f, 0f, 0.1f, 0.5f);
            content.AddRect(70, 15, 10, 10);
            content.Fill();

            content.AddRect(50, 15, 10, 10);
            content.Fill();
        }

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        IReadOnlyList<PdfLayoutPath> paths = Assert.Single(layout.Pages).Paths;
        Assert.Equal(8, paths.Count);

        float[] expectedCompositeRgb = PDDeviceCMYK.Instance.ToRGB([0.9f, 0.1f, 0.1f, 0.5f]);
        const float browserColorTolerance = (1f / 255f) + 0.0001f;
        foreach (PdfLayoutPath path in paths.Skip(1).Take(4))
        {
            PdfLayoutColor composite = Assert.IsType<PdfLayoutColor>(path.FillColor);
            Assert.InRange(MathF.Abs(composite.Red - expectedCompositeRgb[0]), 0f, browserColorTolerance);
            Assert.InRange(MathF.Abs(composite.Green - expectedCompositeRgb[1]), 0f, browserColorTolerance);
            Assert.InRange(MathF.Abs(composite.Blue - expectedCompositeRgb[2]), 0f, browserColorTolerance);
            Assert.Equal(["Cyan", "Magenta", "Yellow", "Black"], path.ColorantNames);
        }

        float[] expectedUncomposedRgb = PDDeviceCMYK.Instance.ToRGB([0f, 0f, 0.1f, 0.5f]);
        float[] expectedSimpleBackdropRgb = PDDeviceCMYK.Instance.ToRGB([0.9f, 0.1f, 0.9f, 0f]);
        PdfLayoutColor simpleBackdrop = Assert.IsType<PdfLayoutColor>(paths[5].FillColor);
        Assert.InRange(MathF.Abs(simpleBackdrop.Red - expectedSimpleBackdropRgb[0]), 0f, browserColorTolerance);
        Assert.InRange(MathF.Abs(simpleBackdrop.Green - expectedSimpleBackdropRgb[1]), 0f, browserColorTolerance);
        Assert.InRange(MathF.Abs(simpleBackdrop.Blue - expectedSimpleBackdropRgb[2]), 0f, browserColorTolerance);

        PdfLayoutColor simpleOverprint = Assert.IsType<PdfLayoutColor>(paths[6].FillColor);
        Assert.InRange(MathF.Abs(simpleOverprint.Red - expectedUncomposedRgb[0]), 0f, browserColorTolerance);
        Assert.InRange(MathF.Abs(simpleOverprint.Green - expectedUncomposedRgb[1]), 0f, browserColorTolerance);
        Assert.InRange(MathF.Abs(simpleOverprint.Blue - expectedUncomposedRgb[2]), 0f, browserColorTolerance);

        PdfLayoutColor differentGeometry = Assert.IsType<PdfLayoutColor>(paths[7].FillColor);
        Assert.Equal(simpleOverprint, differentGeometry);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement[] vectorPaths = dom.Descendants()
            .Where(element => element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null)
            .ToArray();
        foreach (XElement path in vectorPaths.Skip(1).Take(4))
        {
            Assert.Equal(vectorPaths[0].Attribute("fill")?.Value, path.Attribute("fill")?.Value);
        }
        Assert.NotEqual(vectorPaths[5].Attribute("fill")?.Value, vectorPaths[6].Attribute("fill")?.Value);
        Assert.Equal(vectorPaths[6].Attribute("fill")?.Value, vectorPaths[7].Attribute("fill")?.Value);
    }

    [Fact]
    public void Convert_DeviceNOverprint_ComposesDeclaredProcessComponentsWithMatchingCmykPath()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDDeviceN deviceN = new(
            ["Cyan", "None"],
            PDDeviceCMYK.Instance,
            CreateType4Function("{ pop pop 1 0 0 0 }", 2, 4));
        PDExtendedGraphicsState overprint = new();
        overprint.SetNonStrokingOverprintControl(true);
        overprint.SetOverprintMode(1);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(0f, 0f, 0f, 1f);
            content.AddRect(10, 10, 20, 20);
            content.Fill();
            content.SetGraphicsStateParameters(overprint);
            content.SetNonStrokingColor(new PDColor([1f, 0f], deviceN));
            content.AddRect(10, 10, 20, 20);
            content.Fill();
        }

        PdfLayoutPath[] paths = Assert.Single(PdfLayoutExtractor.Extract(document).Pages).Paths.ToArray();
        Assert.Equal(2, paths.Length);
        PdfLayoutColor backdrop = Assert.IsType<PdfLayoutColor>(paths[0].FillColor);
        PdfLayoutColor overprinted = Assert.IsType<PdfLayoutColor>(paths[1].FillColor);
        Assert.Equal(backdrop, overprinted);

        float[] expectedRgb = PDDeviceCMYK.Instance.ToRGB([1f, 0f, 0f, 1f]);
        const float tolerance = (1f / 255f) + 0.0001f;
        Assert.InRange(MathF.Abs(overprinted.Red - expectedRgb[0]), 0f, tolerance);
        Assert.InRange(MathF.Abs(overprinted.Green - expectedRgb[1]), 0f, tolerance);
        Assert.InRange(MathF.Abs(overprinted.Blue - expectedRgb[2]), 0f, tolerance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Convert_SeparationAndDeviceCmykOverprint_NoOpUsesContainingBackdrop(bool spotOnTop)
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDSeparation spot = new(
            "GWG Green",
            PDDeviceCMYK.Instance,
            CreateType4Function(
                spotOnTop ? "{ pop 0.005 0 0.01 0 }" : "{ pop 0.5 0 1 0 }",
                1,
                4));
        PDExtendedGraphicsState overprint = new();
        overprint.SetNonStrokingOverprintControl(true);
        overprint.SetOverprintMode(1);

        PDColor spotColor = new([1f], spot);
        PDColor processColor = new(
            spotOnTop ? [0.5f, 0f, 1f, 0f] : [0.005f, 0f, 0.01f, 0f],
            PDDeviceCMYK.Instance);
        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(spotOnTop ? processColor : spotColor);
            content.AddRect(10, 10, 20, 20);
            content.Fill();
            content.SetGraphicsStateParameters(overprint);
            content.SetNonStrokingColor(spotOnTop ? spotColor : processColor);
            content.AddRect(12, 12, 16, 16);
            content.Fill();
        }

        PdfLayoutPath[] paths = Assert.Single(PdfLayoutExtractor.Extract(document).Pages).Paths.ToArray();
        Assert.Equal(2, paths.Length);
        Assert.Equal(paths[0].FillColor, paths[1].FillColor);
        Assert.Contains("GWG Green", paths[spotOnTop ? 1 : 0].ColorantNames);

        XElement[] vectorPaths = ParseHtml(PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document)).Html)
            .Descendants()
            .Where(element => element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null)
            .ToArray();
        Assert.Equal(vectorPaths[0].Attribute("fill")?.Value, vectorPaths[1].Attribute("fill")?.Value);
    }

    [Fact]
    public void Convert_DeviceNBackdropWithProcessAndSeparationNoOps_PreservesRenderedFill()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDDeviceN backdropSpace = new(
            ["Black", "GWG Green"],
            PDDeviceCMYK.Instance,
            CreateType4Function("{ pop pop 0.5 0 1 0.5 }", 2, 4));
        PDSeparation black = new(
            "Black",
            PDDeviceCMYK.Instance,
            CreateType4Function("{ 0 0 0 4 -1 roll }", 1, 4));
        PDColor backdropColor = new([0.5f, 1f], backdropSpace);
        PDExtendedGraphicsState overprintModeZero = new();
        overprintModeZero.SetNonStrokingOverprintControl(true);
        overprintModeZero.SetOverprintMode(0);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(backdropColor);
            content.AddRect(10, 10, 30, 30);
            content.Fill();

            content.SetGraphicsStateParameters(overprintModeZero);
            content.SetNonStrokingColor(0f, 0f, 0f, 0.5f);
            content.SetStrokingColor(backdropColor);
            content.AddRect(12, 12, 26, 26);
            content.FillAndStroke();

            content.SetNonStrokingColor(new PDColor([0.5f], black));
            content.SetStrokingColor(backdropColor);
            content.AddRect(12, 12, 26, 26);
            content.FillAndStroke();
        }

        PdfLayoutPath[] paths = Assert.Single(PdfLayoutExtractor.Extract(document).Pages).Paths.ToArray();
        Assert.Equal(3, paths.Length);
        Assert.All(paths.Skip(1), path => Assert.Equal(paths[0].FillColor, path.FillColor));
    }

    [Fact]
    public void Convert_OpaqueOverprintCover_NeutralizesNearIdenticalPaintFringeOnly()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDExtendedGraphicsState normalPaint = new();
        normalPaint.SetNonStrokingOverprintControl(false);
        normalPaint.SetOverprintMode(0);
        PDExtendedGraphicsState overprint = new();
        overprint.SetNonStrokingOverprintControl(true);
        overprint.SetOverprintMode(0);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetGraphicsStateParameters(normalPaint);
            content.SetNonStrokingColor(0.5f, 0f, 1f, 0f);
            content.SetStrokingColor(1f);
            content.AddRect(10f, 10f, 20f, 20f);
            content.FillAndStroke();

            content.SetGraphicsStateParameters(overprint);
            content.SetNonStrokingColor(1f);
            content.SetStrokingColor(1f);
            content.AddRect(10.05f, 10.04f, 20f, 20f);
            content.FillAndStroke();

            content.SetGraphicsStateParameters(normalPaint);
            content.SetNonStrokingColor(0.5f, 0f, 1f, 0f);
            content.SetStrokingColor(1f);
            content.AddRect(50f, 10f, 20f, 20f);
            content.FillAndStroke();

            content.SetGraphicsStateParameters(overprint);
            content.SetNonStrokingColor(1f);
            content.SetStrokingColor(1f);
            content.AddRect(50.2f, 10f, 20f, 20f);
            content.FillAndStroke();
        }

        PdfLayoutPath[] paths = Assert.Single(PdfLayoutExtractor.Extract(document).Pages).Paths.ToArray();
        Assert.Equal(4, paths.Length);
        Assert.Equal(paths[1].FillColor, paths[0].FillColor);
        Assert.Equal(paths[1].Stroke?.Color, paths[0].Stroke?.Color);
        Assert.NotEqual(paths[3].FillColor, paths[2].FillColor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Convert_SeparationAndDeviceCmykStencilOverprint_NoOpUsesContainingBackdrop(bool spotOnTop)
    {
        using PDDocument document = CreateSeparationStencilOverprintDocument(spotOnTop);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutPath backdrop = Assert.Single(page.Paths);
        PdfLayoutImage image = Assert.Single(page.Images);
        Assert.Equal(backdrop.FillColor, image.OverprintCompositeColor);

        XElement convertedImage = Assert.Single(ParseHtml(PdfHtmlConverter.Convert(layout).Html)
            .Descendants(), element => element.Name.LocalName == "img");
        Assert.StartsWith("data:image/svg+xml;base64,", convertedImage.Attribute("src")?.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_UniformIndexedDeviceNOverprint_ComposesMatchingCmykClipBackdrop()
    {
        using PDDocument document = CreateUniformIndexedDeviceNClipOverprintDocument();

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutPath backdrop = Assert.Single(page.Paths);
        PdfLayoutImage image = Assert.Single(page.Images);
        PdfLayoutColor composite = Assert.IsType<PdfLayoutColor>(image.OverprintCompositeColor);
        Assert.Equal(composite, backdrop.FillColor);

        XElement convertedImage = Assert.Single(ParseHtml(PdfHtmlConverter.Convert(layout).Html)
            .Descendants(), element => element.Name.LocalName == "img");
        Assert.StartsWith("data:image/svg+xml;base64,", convertedImage.Attribute("src")?.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_UniformSeparationImage_ReusesMatchingClippedSpotBackdrop()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDSeparation spot = new(
            "GWG Green",
            PDDeviceCMYK.Instance,
            CreateType4Function("{ dup 0.5 mul exch 0 exch 0 }", 1, 4));
        PDImageXObject image = CreateRawImage(document, 1, 1, 8, spot, [255]);
        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(new PDColor([1f], spot));
            content.AddRect(10, 10, 30, 30);
            content.Fill();
            content.AddRect(10, 10, 30, 30);
            content.Clip();
            content.DrawImage(image, 9.88f, 9.88f, 30.24f, 30.24f);
        }

        PdfLayoutPage layoutPage = Assert.Single(PdfLayoutExtractor.Extract(document).Pages);
        Assert.Equal(Assert.Single(layoutPage.Paths).FillColor, Assert.Single(layoutPage.Images).OverprintCompositeColor);
    }

    [Fact]
    public void Convert_UniformSeparationImage_PreservesDifferentSpotTint()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDSeparation spot = new(
            "GWG Green",
            PDDeviceCMYK.Instance,
            CreateType4Function("{ dup 0.5 mul exch 0 exch 0 }", 1, 4));
        PDImageXObject image = CreateRawImage(document, 1, 1, 8, spot, [128]);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(new PDColor([1f], spot));
            content.AddRect(10, 10, 30, 30);
            content.Fill();
            content.DrawImage(image, 12, 12, 20, 20);
        }

        PdfLayoutImage layoutImage = Assert.Single(Assert.Single(PdfLayoutExtractor.Extract(document).Pages).Images);
        Assert.Null(layoutImage.OverprintCompositeColor);
    }

    [Fact]
    public void Convert_BlackOnlyIndexedCmykOverprint_UsesMultiplyBlendOnlyForBlackPalette()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDIndexed blackPalette = PDIndexed.Create(
            PDDeviceCMYK.Instance,
            1,
            [0, 0, 0, 0, 0, 0, 0, 255]);
        PDIndexed cyanPalette = PDIndexed.Create(
            PDDeviceCMYK.Instance,
            1,
            [0, 0, 0, 0, 255, 0, 0, 0]);
        PDImageXObject blackImage = CreateRawImage(document, 2, 1, 8, blackPalette, [0, 1]);
        PDImageXObject cyanImage = CreateRawImage(document, 2, 1, 8, cyanPalette, [0, 1]);
        PDSeparation spot = new(
            "Spot Green",
            PDDeviceCMYK.Instance,
            CreateType4Function("{ dup 0.5 mul exch 0 exch 0 }", 1, 4));
        PDExtendedGraphicsState overprint = new();
        overprint.SetNonStrokingOverprintControl(true);
        overprint.SetOverprintMode(1);

        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(new PDColor([1f], spot));
            content.AddRect(10, 10, 20, 20);
            content.Fill();
            content.AddRect(40, 10, 20, 20);
            content.Fill();
            content.AddRect(70, 10, 20, 20);
            content.Fill();
            content.SetGraphicsStateParameters(overprint);
            content.DrawImage(blackImage, 10, 10, 20, 20);
            content.DrawImage(cyanImage, 40, 10, 20, 20);
            content.SaveGraphicsState();
            content.MoveTo(70, 10);
            content.LineTo(90, 10);
            content.LineTo(80, 30);
            content.ClosePath();
            content.Clip();
            content.DrawImage(blackImage, 70, 10, 20, 20);
            content.RestoreGraphicsState();
        }

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutImage[] images = Assert.Single(layout.Pages).Images.ToArray();
        Assert.True(images[0].MultiplyOverprint);
        Assert.False(images[1].MultiplyOverprint);
        Assert.False(images[2].MultiplyOverprint);

        XElement[] convertedImages = ParseHtml(PdfHtmlConverter.Convert(layout).Html)
            .Descendants()
            .Where(element => element.Name.LocalName == "img")
            .ToArray();
        Assert.Contains("mix-blend-mode:multiply", convertedImages[0].Attribute("style")?.Value);
        Assert.DoesNotContain("mix-blend-mode:multiply", convertedImages[1].Attribute("style")?.Value);
        Assert.DoesNotContain("mix-blend-mode:multiply", convertedImages[2].Attribute("style")?.Value);
    }

    [Fact]
    public void Convert_UniformIndexedDeviceNOverprint_KnocksOutDeclaredZeroProcessComponents()
    {
        using PDDocument document = CreateUniformIndexedDeviceNClipOverprintDocument(
            ["Cyan", "Yellow", "Black", "None"],
            [255, 0, 0, 0]);

        PdfLayoutPage page = Assert.Single(PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        }).Pages);
        PdfLayoutColor composite = Assert.IsType<PdfLayoutColor>(Assert.Single(page.Images).OverprintCompositeColor);

        float[] expectedRgb = PDDeviceCMYK.Instance.ToRGB([1f, 0f, 0f, 0f]);
        const float tolerance = (1f / 255f) + 0.0001f;
        Assert.InRange(MathF.Abs(composite.Red - expectedRgb[0]), 0f, tolerance);
        Assert.InRange(MathF.Abs(composite.Green - expectedRgb[1]), 0f, tolerance);
        Assert.InRange(MathF.Abs(composite.Blue - expectedRgb[2]), 0f, tolerance);
    }

    [Fact]
    public void Convert_OverprintingIndexedDeviceNImage_PreservesUnderlyingAbsentProcessColorant()
    {
        using PDDocument document = CreateIndexedDeviceNOverprintDocument(
            imageOverprint: true,
            imageColorants: ["Cyan", "Black", "SpotGreen", "SpotRed"]);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutPath spotPath = Assert.Single(page.Paths);
        PdfLayoutImage image = Assert.Single(page.Images);
        Assert.Equal(
            [
                new PdfLayoutPaintOperation(PdfLayoutPaintOperationKind.Path, spotPath.Index),
                new PdfLayoutPaintOperation(PdfLayoutPaintOperationKind.Image, image.Index)
            ],
            page.PaintOperations);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement[] orderedPaints = dom.Descendants()
            .Where(element =>
                element.Name.LocalName == "img" ||
                (element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "0"))
            .ToArray();

        Assert.Equal(["path", "img", "path"], orderedPaints.Select(element => element.Name.LocalName));
    }

    [Fact]
    public void Convert_OverprintingIndexedDeviceNImage_PreservesPartiallyAbsentProcessColorants()
    {
        using PDDocument document = CreateIndexedDeviceNOverprintDocument(
            imageOverprint: true,
            imageColorants: ["Cyan", "Black", "SpotGreen", "SpotRed"],
            underpaintProcessComponents: [0f, 0f, 1f, 1f],
            underpaintInset: 4f);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        Assert.Equal(2, dom.Descendants().Count(element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "0"));
    }

    [Fact]
    public void Convert_OverprintingIndexedDeviceNImage_DoesNotReplayMatchingSpotColorant()
    {
        using PDDocument document = CreateIndexedDeviceNOverprintDocument(
            imageOverprint: true,
            imageColorants: ["Cyan", "Black", "SpotGreen", "SpotRed"],
            underpaintSpotColorant: "SpotGreen",
            underpaintInset: 4f);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "0");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Convert_IndexedDeviceNImage_DoesNotReplayOrdinaryOrMatchingProcessPaint(
        bool imageOverprint,
        bool imageContainsProcessYellow)
    {
        string[] imageColorants = imageContainsProcessYellow
            ? ["Cyan", "Black", "SpotGreen", "Yellow"]
            : ["Cyan", "Black", "SpotGreen", "SpotRed"];
        using PDDocument document = CreateIndexedDeviceNOverprintDocument(imageOverprint, imageColorants);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);

        Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "0");
    }

    [Fact]
    public void Convert_ConsecutiveOverprintingDeviceNImages_PreserveBothUnderlyingProcessMarks()
    {
        using PDDocument document = CreateIndexedDeviceNOverprintDocument(
            imageOverprint: true,
            imageColorants: ["Cyan", "Black", "SpotGreen", "SpotRed"],
            placementCount: 2);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);

        Assert.Equal(2, dom.Descendants().Count(element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "0"));
        Assert.Equal(2, dom.Descendants().Count(element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "1"));
    }

    [Fact]
    public void Convert_FormScopedClips_AreAppliedToIndividualPaths()
    {
        using PDDocument document = CreateFormScopedClipDocument();

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutPage page = Assert.Single(layout.Pages);
        Assert.Equal(2, page.Paths.Count);
        Assert.NotNull(page.Paths[0].ClipBounds);
        Assert.NotNull(page.Paths[1].ClipBounds);
        Assert.NotEqual(page.Paths[0].ClipBounds, page.Paths[1].ClipBounds);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        XElement[] paths = dom.Descendants()
            .Where(element => element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null)
            .ToArray();
        Assert.Equal(2, paths.Length);
        Assert.All(paths, path => Assert.StartsWith("url(#pdf-vector-page-1-", path.Attribute("clip-path")?.Value));
        Assert.Equal(2, dom.Descendants().Count(element =>
            element.Name.LocalName == "clipPath" && element.Attribute("id")?.Value.Contains("path-clip", StringComparison.Ordinal) == true));
        Assert.All(dom.Descendants().Where(element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value.Contains("path-clip", StringComparison.Ordinal) == true), clipPath =>
            Assert.Contains(clipPath.Descendants(), element => element.Name.LocalName == "path"));
    }

    [Fact]
    public void Convert_NestedFormLateClipEmitsExactVectorAndImageClips()
    {
        using PDDocument document = CreateNestedLateClipDocument();

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutPage page = Assert.Single(layout.Pages);
        Assert.Equal(2, page.Paths.Count);
        Assert.Equal(2, page.Paths[1].ClipPaths.Count);
        Assert.Equal(3, Assert.Single(page.Images).ClipPaths.Count);
        Assert.DoesNotContain(layout.Diagnostics, diagnostic => diagnostic.Code == "path-clipping-unsupported");

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        XElement clippedTile = Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "1");
        Assert.Contains("path-clip-1", clippedTile.Attribute("clip-path")?.Value, StringComparison.Ordinal);
        XElement vectorClip = Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value.EndsWith("path-clip-1", StringComparison.Ordinal) == true);
        XElement vectorClipPath = Assert.Single(vectorClip.Descendants(), element => element.Name.LocalName == "path");
        Assert.Equal("nonzero", vectorClipPath.Attribute("clip-rule")?.Value);
        Assert.Contains("L", vectorClipPath.Attribute("d")?.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(vectorClip.Descendants(), element => element.Name.LocalName == "rect");

        XElement image = Assert.Single(ElementsByClass(dom, "pdf-image"));
        Assert.Equal("img", image.Name.LocalName);
        Assert.Contains("clip-path:url(#pdf-image-page-1-clip-0)", image.Attribute("style")?.Value, StringComparison.Ordinal);
        XElement imageClip = Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value == "pdf-image-page-1-clip-0");
        Assert.Equal("objectBoundingBox", imageClip.Attribute("clipPathUnits")?.Value);
        Assert.Contains(imageClip.Descendants(), element =>
            element.Name.LocalName == "path" && element.Attribute("d")?.Value.Contains("L", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Convert_LineAndCubicRectangularImageClipChain_EmitsItsSingleIntersection()
    {
        static PdfLayoutClipPath Rectangle(float x, float y, float width, float height)
        {
            PdfLayoutRectangle bounds = new(x, y, width, height);
            return new PdfLayoutClipPath(
                [
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, bounds.X, bounds.Y, 0f, 0f, 0f, 0f),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.Right, bounds.Y, 0f, 0f, 0f, 0f),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.Right, bounds.Bottom, 0f, 0f, 0f, 0f),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.X, bounds.Bottom, 0f, 0f, 0f, 0f),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.X, bounds.Y, 0f, 0f, 0f, 0f),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
                ],
                bounds,
                1);
        }

        static PdfLayoutClipPath CubicRectangle(float x, float y, float width, float height)
        {
            PdfLayoutRectangle bounds = new(x, y, width, height);
            return new PdfLayoutClipPath(
                [
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, bounds.X, bounds.Y, 0f, 0f, 0f, 0f),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.CurveTo, bounds.X, bounds.Y, bounds.X, bounds.Bottom, bounds.X, bounds.Bottom),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.CurveTo, bounds.X, bounds.Bottom, bounds.Right, bounds.Bottom, bounds.Right, bounds.Bottom),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.CurveTo, bounds.Right, bounds.Bottom, bounds.Right, bounds.Y, bounds.Right, bounds.Y),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.CurveTo, bounds.Right, bounds.Y, bounds.X, bounds.Y, bounds.X, bounds.Y),
                    new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
                ],
                bounds,
                1);
        }

        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutImage image = new(
            0,
            "image",
            PdfLayoutImageKind.XObject,
            new PdfLayoutRectangle(100f, 100f, 100f, 100f),
            new PdfLayoutTransform(100f, 0f, 0f, 100f, 100f, 100f),
            1,
            1,
            8,
            "DeviceRGB",
            false,
            "Im0",
            clipPaths:
            [
                Rectangle(0f, 0f, 612f, 792f),
                Rectangle(80f, 80f, 140f, 140f),
                CubicRectangle(100f, 100f, 100f, 100f)
            ]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [image],
            [],
            [],
            [],
            []);
        PdfLayoutDocument layout = new(
            [page],
            [new PdfLayoutImageAsset("image", "assets/images/image.png", "image/png", [1, 2, 3])],
            []);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);

        XElement clip = Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value == "pdf-image-page-1-clip-0");
        Assert.DoesNotContain(dom.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value.StartsWith("pdf-image-page-1-clip-0-step-", StringComparison.Ordinal) == true);
        Assert.Equal("M 0 0 L 1 0 L 1 1 L 0 1 Z", Assert.Single(clip.Elements()).Attribute("d")?.Value);
    }

    [Fact]
    public void Convert_MixedImageClipChain_OmitsContainingRectangleAncestors()
    {
        static PdfLayoutClipPath Clip(PdfLayoutRectangle bounds, params PdfLayoutPathCommand[] commands) =>
            new(commands, bounds, 1);

        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutRectangle imageBounds = new(100f, 100f, 100f, 100f);
        PdfLayoutClipPath pageRectangle = Clip(
            pageBounds,
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, 0f, 0f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 612f, 0f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 612f, 792f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 0f, 792f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f));
        PdfLayoutClipPath triangle = Clip(
            imageBounds,
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, 100f, 100f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 200f, 100f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 150f, 200f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f));
        PdfLayoutImage image = new(
            0,
            "image",
            PdfLayoutImageKind.XObject,
            imageBounds,
            new PdfLayoutTransform(100f, 0f, 0f, 100f, 100f, 100f),
            1,
            1,
            8,
            "DeviceRGB",
            false,
            "Im0",
            clipPaths: [pageRectangle, triangle]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [image],
            [],
            [],
            [],
            []);
        PdfLayoutDocument layout = new(
            [page],
            [new PdfLayoutImageAsset("image", "assets/images/image.png", "image/png", [1, 2, 3])],
            []);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);

        XElement clip = Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value == "pdf-image-page-1-clip-0");
        Assert.DoesNotContain(dom.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value.StartsWith("pdf-image-page-1-clip-0-step-", StringComparison.Ordinal) == true);
        Assert.Equal("M 0 0 L 1 0 L 0.5 1 Z", Assert.Single(clip.Elements()).Attribute("d")?.Value);
    }

    [Theory]
    [InlineData(43, 43, 42, false)]
    [InlineData(45, 43, 42, true)]
    public void Convert_UniformClippedImage_OmitsClipOnlyWhenItMatchesContainingUnderpaint(
        byte imageRed,
        byte imageGreen,
        byte imageBlue,
        bool expectsClip)
    {
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutRectangle imageBounds = new(100f, 100f, 100f, 100f);
        PdfLayoutColor backdrop = new(43f / 255f, 43f / 255f, 42f / 255f, 1f, "DeviceCMYK");
        PdfLayoutPathCommand[] rectangle =
        [
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, 100f, 100f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 200f, 100f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 200f, 200f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 100f, 200f, 0f, 0f, 0f, 0f),
            new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
        ];
        PdfLayoutClipPath containingClip = new(rectangle, imageBounds, 1);
        PdfLayoutPath underpaint = new(
            0,
            rectangle,
            imageBounds,
            backdrop,
            null,
            1,
            clipPaths: [containingClip]);
        PdfLayoutClipPath triangle = new(
            [
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, 100f, 100f, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 200f, 100f, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 150f, 200f, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
            ],
            imageBounds,
            1);
        PdfLayoutImage image = new(
            0,
            "image",
            PdfLayoutImageKind.XObject,
            imageBounds,
            new PdfLayoutTransform(100f, 0f, 0f, 100f, 100f, 100f),
            1,
            1,
            1,
            "DeviceGray",
            false,
            "Im0",
            clipPaths: [triangle]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [image],
            [underpaint],
            [],
            [],
            [],
            [],
            paintOperations:
            [
                new PdfLayoutPaintOperation(PdfLayoutPaintOperationKind.Path, underpaint.Index),
                new PdfLayoutPaintOperation(PdfLayoutPaintOperationKind.Image, image.Index)
            ]);
        PdfLayoutColor imageColor = new(
            imageRed / 255f,
            imageGreen / 255f,
            imageBlue / 255f,
            1f,
            "DeviceCMYK");
        PdfLayoutDocument layout = new(
            [page],
            [new PdfLayoutImageAsset("image", "assets/images/image.png", "image/png", [1, 2, 3], imageColor)],
            []);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        XElement renderedImage = Assert.Single(ElementsByClass(dom, "pdf-image"));

        Assert.Equal(expectsClip, renderedImage.Attribute("style")?.Value.Contains("clip-path", StringComparison.Ordinal) == true);
        Assert.Equal(expectsClip, dom.Descendants().Any(element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value == "pdf-image-page-1-clip-0"));
    }

    [Fact]
    public void Convert_TransparencyGroup_EmitsInvokingBlendMode()
    {
        using PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDTransparencyGroup group = new(new PDStream(document));
        group.SetBBox(new PDRectangle(0, 0, 100, 100));
        group.SetGroup(new PDTransparencyGroupAttributes());
        using (Stream formContent = group.GetContentStream().CreateOutputStream())
        {
            formContent.Write(Encoding.ASCII.GetBytes("0 1 1 0 k\n0 0 100 100 re\nf\n"));
        }

        PDExtendedGraphicsState graphicsState = new();
        graphicsState.SetBlendMode(BlendMode.MULTIPLY);
        using (PDPageContentStream pageContent = new(document, page))
        {
            pageContent.SetGraphicsStateParameters(graphicsState);
            pageContent.DrawForm(group);
        }

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutVectorGroup extractedGroup = Assert.Single(Assert.Single(layout.Pages).VectorGroups);
        Assert.Equal(BlendMode.MULTIPLY, extractedGroup.BlendMode);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        Assert.Contains("style=\"mix-blend-mode:multiply\"", html.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_CmykBlendResultIndicator_FlattensToRecordedResultColor()
    {
        using PDDocument document = CreateCmykBlendResultIndicatorDocument(matchingResult: true);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutVectorGroup blendedGroup = Assert.Single(
            page.VectorGroups,
            group => group.ParentIndex.HasValue && group.FirstPathIndex == group.LastPathIndex);
        Assert.Equal(BlendMode.NORMAL, blendedGroup.BlendMode);
        Assert.Equal(page.Paths[2].FillColor, page.Paths[1].FillColor);
        Assert.Contains(
            page.Diagnostics,
            diagnostic => diagnostic.Code == "native-blend-result-flattened");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        Assert.DoesNotContain("mix-blend-mode:hard-light", html.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_CmykBlendWithDifferentResult_PreservesBlendMode()
    {
        using PDDocument document = CreateCmykBlendResultIndicatorDocument(matchingResult: false);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutVectorGroup blendedGroup = Assert.Single(
            page.VectorGroups,
            group => group.ParentIndex.HasValue && group.FirstPathIndex == group.LastPathIndex);
        Assert.Equal(BlendMode.HARD_LIGHT, blendedGroup.BlendMode);
        Assert.DoesNotContain(
            page.Diagnostics,
            diagnostic => diagnostic.Code == "native-blend-result-flattened");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        Assert.Contains("mix-blend-mode:hard-light", html.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Convert_NonKnockoutDeviceCmykBlend_PrecomposesInDeclaredBlendSpace(bool isolated)
    {
        using PDDocument document = CreateSimpleDeviceCmykBlendDocument(knockout: false, isolated);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutVectorGroup blendedGroup = Assert.Single(
            page.VectorGroups,
            group => group.ParentIndex.HasValue && group.FirstPathIndex == group.LastPathIndex);
        Assert.Equal(BlendMode.NORMAL, blendedGroup.BlendMode);
        Assert.Equal(new PdfLayoutColor(0f, 1f, 0f, 1f, "DeviceCMYK"), page.Paths[1].FillColor);
        Assert.Contains(
            page.Diagnostics,
            diagnostic => diagnostic.Code == "native-devicecmyk-blend-flattened");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        Assert.DoesNotContain("mix-blend-mode:difference", html.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_KnockoutDeviceCmykBlend_PreservesBlendMode()
    {
        using PDDocument document = CreateSimpleDeviceCmykBlendDocument(knockout: true, isolated: false);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfLayoutVectorGroup blendedGroup = Assert.Single(
            page.VectorGroups,
            group => group.ParentIndex.HasValue && group.FirstPathIndex == group.LastPathIndex);
        Assert.Equal(BlendMode.DIFFERENCE, blendedGroup.BlendMode);
        Assert.DoesNotContain(
            page.Diagnostics,
            diagnostic => diagnostic.Code == "native-devicecmyk-blend-flattened");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        Assert.Contains("mix-blend-mode:difference", html.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 1)]
    [InlineData(false, false, 0)]
    [InlineData(false, true, 0)]
    public void Extract_TransparencyGroupFallback_SelectsOnlyCompactKnockoutGroups(
        bool knockout,
        bool isolated,
        int expectedFallbacks)
    {
        using PDDocument document = CreateCompactTransparencyGroupDocument(knockout, isolated);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutImage[] fallbacks = Assert.Single(layout.Pages).Images
            .Where(image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback)
            .ToArray();
        Assert.Equal(expectedFallbacks, fallbacks.Length);
        Assert.Equal(expectedFallbacks, layout.ImageAssets.Count(asset =>
            asset.AssetId.Contains("transparency-group", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    public void Extract_TransparencyGroupFallback_SelectsOnlyComplexIsolatedDeviceCmykBlends(
        bool isolated,
        bool complexSource,
        int expectedFallbacks)
    {
        using PDDocument document = CreateSimpleDeviceCmykBlendDocument(
            knockout: false,
            isolated,
            complexSource);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutImage[] fallbacks = Assert.Single(layout.Pages).Images
            .Where(image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback)
            .ToArray();
        Assert.Equal(expectedFallbacks, fallbacks.Length);
        if (expectedFallbacks > 0)
        {
            Assert.InRange(fallbacks[0].Bounds.Width, 100.9f, 102.1f);
            Assert.InRange(fallbacks[0].Bounds.Height, 100.9f, 102.1f);
        }
    }

    [Theory]
    [InlineData("Alpha")]
    [InlineData("Luminosity")]
    public void Extract_TransparencyGroupFallback_SelectsCompactSoftMaskedVectorGroups(string subtype)
    {
        const float scale = 3f;
        using PDDocument document = CreateSoftMaskedTransparencyGroupDocument(subtype, includeText: false);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutImage fallback = Assert.Single(
            Assert.Single(layout.Pages).Images,
            image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback);
        Assert.InRange(fallback.Bounds.Width, 40.9f, 42.1f);
        Assert.InRange(fallback.Bounds.Height, 40.9f, 42.1f);
        using BufferedImage fullPage = new PDFRenderer(document).RenderImage(0, scale, ImageType.RGB);
        AssertFallbackMatchesFullPageCrop(layout, fallback, fullPage, scale);
    }

    [Fact]
    public void Convert_TransparencyGroupFallback_SelectsSoftMaskedTextWithoutFlatteningSurroundingText()
    {
        using PDDocument document = CreateSoftMaskedTransparencyGroupDocument("Luminosity", includeText: true);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfTextRun masked = Assert.Single(page.Runs, run => run.Text.Contains("MASKED", StringComparison.Ordinal));
        PdfTextRun surrounding = Assert.Single(
            page.Runs,
            run => run.Text.Contains("Selectable outside", StringComparison.Ordinal));
        PdfLayoutImage fallback = Assert.Single(
            page.Images,
            image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback);
        Assert.True(RectanglesOverlap(masked.PageBounds, fallback.Bounds));
        Assert.False(RectanglesOverlap(surrounding.PageBounds, fallback.Bounds));

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        string visibleText = string.Concat(dom.DescendantNodes().OfType<XText>().Select(static text => text.Value));
        Assert.Contains("Selectable outside", visibleText, StringComparison.Ordinal);
        Assert.DoesNotContain("MASKED", visibleText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_ComplexArtworkFallback_PreservesShapeAlphaRegionAndSelectableText()
    {
        using PDDocument document = CreateShapeAlphaArtworkDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        PdfLayoutImage fallback = Assert.Single(
            layoutPage.Images,
            static image => image.Kind == PdfLayoutImageKind.ComplexArtworkFallback);
        Assert.Equal("complex-artwork", fallback.SourceName);
        Assert.InRange(fallback.Bounds.Width, 121.9f, 122.1f);
        Assert.InRange(fallback.Bounds.Height, 61.9f, 62.1f);
        Assert.Contains(
            layoutPage.Diagnostics,
            static diagnostic => diagnostic.Code == "shape-alpha-vector-unsupported");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement fallbackImage = Assert.Single(
            ElementsByClass(dom, "pdf-image"),
            element => element.Attribute("data-source-name")?.Value == "complex-artwork");
        Assert.Contains("Selectable outside artwork", dom.Root!.Value, StringComparison.Ordinal);
        Assert.Contains("Selectable artwork label", dom.Root.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(
            dom.Descendants(),
            element => element.Name.LocalName == "path" &&
                element.Attribute("data-path-index") is not null);
        Assert.Equal(
            fallback.AssetId,
            fallbackImage.Attribute("data-asset-id")?.Value);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        BrowserRenderComparison comparison = await CompareRenderedGeometryAsync(document, layout, page);
        Assert.True(comparison.Mismatches.Count == 0, string.Join(Environment.NewLine, comparison.Mismatches));
        Assert.True(await page.GetByText("Selectable outside artwork", new PageGetByTextOptions
        {
            Exact = true
        }).IsVisibleAsync());
        Assert.True(await page.GetByText("Selectable artwork label", new PageGetByTextOptions
        {
            Exact = true
        }).IsVisibleAsync());
    }

    [Fact]
    public async Task Convert_ComplexArtworkFallback_PreservesNonRectangularShadingClip()
    {
        using PDDocument document = CreateComplexClippedShadingArtworkDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        PdfLayoutImage fallback = Assert.Single(
            layoutPage.Images,
            static image => image.Kind == PdfLayoutImageKind.ComplexArtworkFallback);
        Assert.InRange(fallback.Bounds.Width, 121.9f, 122.1f);
        Assert.InRange(fallback.Bounds.Height, 61.9f, 62.1f);
        Assert.Contains(
            layoutPage.Diagnostics,
            static diagnostic => diagnostic.Code == "shading-clip-vector-unsupported");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        Assert.Single(
            ElementsByClass(dom, "pdf-image"),
            element => element.Attribute("data-source-name")?.Value == "complex-artwork");
        Assert.Contains("Selectable clipped artwork", dom.Root!.Value, StringComparison.Ordinal);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        BrowserRenderComparison comparison = await CompareRenderedGeometryAsync(document, layout, page);
        Assert.True(comparison.Mismatches.Count == 0, string.Join(Environment.NewLine, comparison.Mismatches));
        Assert.True(await page.GetByText("Selectable clipped artwork", new PageGetByTextOptions
        {
            Exact = true
        }).IsVisibleAsync());
    }

    [Theory]
    [InlineData(false, 255, 0)]
    [InlineData(true, 0, 255)]
    public void Extract_ImageMask_ExportsTintedTransparentPng(
        bool invertedDecode,
        int expectedFirstAlpha,
        int expectedSecondAlpha)
    {
        using PDDocument document = CreateImageMaskDocument(invertedDecode);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfLayoutImage image = Assert.Single(Assert.Single(layout.Pages).Images);
        PdfLayoutImageAsset asset = Assert.Single(layout.ImageAssets, candidate => candidate.AssetId == image.AssetId);
        Assert.Equal("image/png", asset.ContentType);
        using BufferedImage decoded = DecodePng(asset.Data);
        Assert.Equal(2, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Equal(expectedFirstAlpha, (int)((uint)decoded.GetRgb(0, 0) >> 24));
        Assert.Equal(expectedSecondAlpha, (int)((uint)decoded.GetRgb(1, 0) >> 24));
        int opaquePixel = expectedFirstAlpha == 255 ? decoded.GetRgb(0, 0) : decoded.GetRgb(1, 0);
        Assert.InRange((opaquePixel >> 16) & 0xff, 50, 52);
        Assert.InRange((opaquePixel >> 8) & 0xff, 101, 103);
        Assert.InRange(opaquePixel & 0xff, 152, 154);
    }

    [Fact]
    public void Extract_TransparencyGroupFallback_MatchesFullPageRenderCrop()
    {
        const float scale = 3f;
        using PDDocument document = CreateCompactTransparencyGroupDocument(knockout: true, isolated: false);

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutImage fallback = Assert.Single(
            Assert.Single(layout.Pages).Images,
            image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback);
        using BufferedImage fullPage = new PDFRenderer(document).RenderImage(0, scale, ImageType.RGB);
        AssertFallbackMatchesFullPageCrop(layout, fallback, fullPage, scale);
    }

    [Fact]
    public void Extract_TransparencyGroupFallback_BatchedRegionsMatchFullPageRenderCrops()
    {
        const float scale = 3f;
        using PDDocument document = CreateMultipleCompactTransparencyGroupDocument();

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutImage[] fallbacks = Assert.Single(layout.Pages).Images
            .Where(image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback)
            .OrderBy(static image => image.Bounds.X)
            .ToArray();
        Assert.Equal(2, fallbacks.Length);
        using BufferedImage fullPage = new PDFRenderer(document).RenderImage(0, scale, ImageType.RGB);
        foreach (PdfLayoutImage fallback in fallbacks)
        {
            AssertFallbackMatchesFullPageCrop(layout, fallback, fullPage, scale);
        }
    }

    private static bool RectanglesOverlap(PdfLayoutRectangle first, PdfLayoutRectangle second)
    {
        return first.Right >= second.X &&
            second.Right >= first.X &&
            first.Bottom >= second.Y &&
            second.Bottom >= first.Y;
    }

    [Fact]
    public void Extract_TransparencyGroupFallback_NonZeroCropBoxMatchesFullPageRenderCrop()
    {
        const float scale = 3f;
        using PDDocument document = CreateCompactTransparencyGroupDocument(knockout: true, isolated: false);
        document.GetPage(0).SetCropBox(new PDRectangle(50, 100, 300, 400));

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutImage fallback = Assert.Single(
            Assert.Single(layout.Pages).Images,
            image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback);
        using BufferedImage fullPage = new PDFRenderer(document).RenderImage(0, scale, ImageType.RGB);
        AssertFallbackMatchesFullPageCrop(layout, fallback, fullPage, scale);
    }

    [Theory]
    [InlineData("fill", true)]
    [InlineData("clipped-image", true)]
    [InlineData("glyph", true)]
    [InlineData("normal-image", false)]
    [InlineData("rgb-backdrop", false)]
    [InlineData("crossing-text", false)]
    [InlineData("crossing-black-overprint", false)]
    [InlineData("crossing-photo", false)]
    [InlineData("same-bounds", false)]
    [InlineData("replacement", false)]
    [InlineData("black-only", false)]
    [InlineData("clipped-image-label", true)]
    [InlineData("opaque-white", false)]
    [InlineData("whole-page", false)]
    [InlineData("oversized-page", false)]
    [InlineData("translucent", false)]
    [InlineData("op-off", false)]
    [InlineData("mode-zero", false)]
    [InlineData("disabled", false)]
    public async Task Extract_ProcessOverprintFallback_PreservesOtherContent(string paint, bool expected)
    {
        using PDDocument document = new();
        PDPage page = new(paint == "oversized-page" ? new PDRectangle(1500, 1500) : new PDRectangle(300, 300));
        document.AddPage(page);
        using (PDPageContentStream content = new(document, page))
        {
            if (paint == "rgb-backdrop") content.SetNonStrokingColor(0f, 1f, 1f);
            else if (paint == "replacement") content.SetNonStrokingColor(1f, 0.5f, 0f, 0f);
            else content.SetNonStrokingColor(1f, 0f, 0f, 0f);
            if (paint == "same-bounds") content.AddRect(50, 50, 30, 30);
            else content.AddRect(30, 30, 90, 90);
            content.Fill();
            content.SaveGraphicsState();
            PDExtendedGraphicsState state = new();
            state.SetNonStrokingOverprintControl(paint != "op-off");
            state.SetOverprintMode(paint == "mode-zero" ? 0 : 1);
            if (paint == "translucent") state.SetNonStrokingAlphaConstant(0.5f);
            content.SetGraphicsStateParameters(state);
            if (paint == "black-only") content.SetNonStrokingColor(0f, 0f, 0f, 1f);
            else content.SetNonStrokingColor(0f, paint == "opaque-white" ? 0f : 1f, 0f, 0f);
            if (paint is "clipped-image" or "clipped-image-label" or "normal-image")
            {
                if (paint != "normal-image")
                {
                    content.MoveTo(50, 50);
                    content.LineTo(80, 50);
                    content.LineTo(50, 80);
                    content.Clip();
                }
                PDImageXObject image = CreateRawImage(document, 1, 1, 8, PDDeviceCMYK.Instance, [0, 255, 0, 0]);
                if (paint == "clipped-image-label") content.DrawImage(image, 35, 35, 60, 60);
                else content.DrawImage(image, 50, 50, 30, 30);
            }
            else if (paint == "glyph")
            {
                content.BeginText();
                content.SetFont(new PDType1Font(PDType1Font.FontName.HELVETICA), 30);
                content.NewLineAtOffset(50, 50);
                content.ShowText("A");
                content.EndText();
            }
            else
            {
                if (paint == "whole-page") content.AddRect(0, 0, 300, 300);
                else content.AddRect(50, 50, 30, 30);
                content.Fill();
            }
            if (paint == "crossing-black-overprint")
            {
                // Keep OPM 1 active. The K-only glyph straddles the right edge
                // of the magenta inset but does not request a replay of its own.
                content.SetNonStrokingColor(0f, 0f, 0f, 1f);
                content.BeginText();
                content.SetFont(new PDType1Font(PDType1Font.FontName.HELVETICA), 20);
                content.NewLineAtOffset(72, 60);
                content.ShowText("A");
                content.EndText();
            }
            content.RestoreGraphicsState();
            content.SetStrokingColor(1f, 0f, 0f);
            content.MoveTo(0, 55);
            content.LineTo(290, 55);
            content.Stroke();
            content.BeginText();
            content.SetFont(new PDType1Font(PDType1Font.FontName.HELVETICA), 10);
            content.NewLineAtOffset(35, paint switch
            {
                "crossing-text" => 60, "clipped-image-label" => 84, _ => 150
            });
            content.ShowText("Independent");
            content.EndText();
            if (paint == "crossing-photo")
            {
                content.DrawImage(CreateRawImage(document, 1, 1, 8, PDDeviceRGB.Instance, [255, 0, 0]),
                    70, 70, 30, 30);
            }
        }

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeProcessOverprintFallbacks = paint != "disabled"
        });
        PdfLayoutPage extracted = Assert.Single(layout.Pages);
        PdfLayoutImage[] crops = extracted.Images
            .Where(image => image.Kind == PdfLayoutImageKind.ProcessOverprintFallback).ToArray();
        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout);
        string html = converted.Html;
        bool supported = RendersProcessOverprint();
        if (Environment.GetEnvironmentVariable("UNPDF_REQUIRE_PROCESS_OVERPRINT") == "1")
        {
            Assert.True(supported, "The renderer failed the independent process overprint control.");
        }

        Assert.Contains("Independent", html, StringComparison.Ordinal);
        Assert.Contains("stroke=\"#FF0000\"", html, StringComparison.OrdinalIgnoreCase);
        if (!supported || !expected)
        {
            // Unsupported renderers and rejected regions must leave the original
            // HTML and referenced resources intact.
            Assert.Empty(crops);
            PdfLayoutDocument original = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
            {
                IncludeImageAssets = true
            });
            Assert.Equal(PdfHtmlConverter.Convert(original).Html, html);
            Assert.Equal(original.ImageAssets.Select(asset => asset.AssetId),
                layout.ImageAssets.Select(asset => asset.AssetId));
            Assert.Equal(original.FontAssets.Select(asset => asset.AssetId),
                layout.FontAssets.Select(asset => asset.AssetId));
            Assert.DoesNotContain("process-overprint", html, StringComparison.Ordinal);
            return;
        }

        Assert.Single(crops);

        Assert.Contains("z-index:1000001;pointer-events:none", html, StringComparison.Ordinal);
        Assert.True(crops[0].Bounds.Width < 50 && crops[0].Bounds.Height < 50);
        using BufferedImage fullPage = new PDFRenderer(document).RenderImage(0, 2f, ImageType.RGB);
        AssertFallbackMatchesFullPageCrop(layout, crops[0], fullPage, 2f);
        if (paint == "fill") Assert.Equal(0x0000FF, fullPage.GetRgb(120, 480) & 0xffffff);
        if (paint == "glyph") await AssertGlyphSelectableUnderOverlayAsync(converted);
    }

    private static async Task AssertGlyphSelectableUnderOverlayAsync(PdfHtmlDocument html)
    {
        using TempDirectory directory = new();
        html.WriteToDirectory(directory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync();
        IPage page = await browser.NewPageAsync();
        await page.GotoAsync(new Uri(Path.Combine(directory.Path, "index.html")).AbsoluteUri);

        ILocator overlay = page.Locator("img[data-source-name='process-overprint']");
        Assert.True(await overlay.EvaluateAsync<bool>("img => img.naturalWidth > 0"));
        LocatorBoundingBoxResult box = Assert.IsType<LocatorBoundingBoxResult>(await overlay.BoundingBoxAsync());
        await page.Mouse.DblClickAsync(box.X + box.Width / 2, box.Y + box.Height / 2);
        Assert.Equal("A", await page.EvaluateAsync<string>("() => getSelection().toString()"));
    }

    private static bool RendersProcessOverprint()
    {
        // Independent renderer control: adding yellow to cyan must produce green
        // instead of yellow. A fractional inset also checks edge composition.
        using PDDocument document = new();
        PDPage page = new(new PDRectangle(30, 30));
        document.AddPage(page);
        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(1f, 0f, 1f, 0f);
            content.AddRect(0, 0, 30, 30);
            content.Fill();
            content.SetNonStrokingColor(1f, 0f, 0f, 0f);
            content.AddRect(7.25f, 3, 15, 24);
            content.Fill();
            PDExtendedGraphicsState state = new();
            state.SetNonStrokingOverprintControl(true);
            state.SetOverprintMode(1);
            content.SetGraphicsStateParameters(state);
            content.SetNonStrokingColor(0f, 0f, 1f, 0f);
            content.AddRect(7.25f, 3, 15, 24);
            content.Fill();
        }
        using BufferedImage image = new PDFRenderer(document).RenderImage(0, 1f, ImageType.RGB);
        int center = image.GetRgb(15, 15) & 0xffffff;
        Assert.True(center is 0x00FF00 or 0xFFFF00, $"Unexpected process control: {center:X6}");
        return center == 0x00FF00 && (image.GetRgb(7, 15) & 0xffffff) == 0x00FF00;
    }

    private static void AssertFallbackMatchesFullPageCrop(
        PdfLayoutDocument layout,
        PdfLayoutImage fallback,
        BufferedImage fullPage,
        float scale)
    {
        PdfLayoutImageAsset asset = Assert.Single(
            layout.ImageAssets,
            candidate => candidate.AssetId == fallback.AssetId);
        using BufferedImage actual = DecodePng(asset.Data);
        int left = Math.Clamp((int)MathF.Floor(fallback.Bounds.X * scale), 0, fullPage.Width - 1);
        int top = Math.Clamp((int)MathF.Floor(fallback.Bounds.Y * scale), 0, fullPage.Height - 1);
        int right = Math.Clamp((int)MathF.Ceiling(fallback.Bounds.Right * scale), left + 1, fullPage.Width);
        int bottom = Math.Clamp((int)MathF.Ceiling(fallback.Bounds.Bottom * scale), top + 1, fullPage.Height);

        Assert.Equal(right - left, actual.Width);
        Assert.Equal(bottom - top, actual.Height);
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                Assert.Equal(fullPage.GetRgb(x, y), actual.GetRgb(x - left, y - top));
            }
        }
    }

    [Fact]
    public void Convert_LuminositySoftMaskedUnderlay_DerivesTextDropShadowGeometry()
    {
        using PDDocument document = CreateLuminositySoftMaskedTextShadowDocument();

        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeTransparencyGroupFallbacks = true
        });

        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfTextRun title = Assert.Single(page.Runs, run => run.Text == "Shadowed title");
        Assert.True(title.Shadow is not null,
            $"title={title.PageBounds}; paths={string.Join(';', page.Paths.Select(path => path.Bounds.ToString()))}; groups={string.Join(';', page.VectorGroups.Select(group => group.Bounds.ToString()))}");
        PdfTextShadow shadow = Assert.IsType<PdfTextShadow>(title.Shadow);
        Assert.InRange(shadow.OffsetX, 1f, 8f);
        Assert.InRange(shadow.OffsetY, 0.5f, 8f);
        Assert.InRange(shadow.BlurRadius, 1f, 6f);
        Assert.Equal(new PdfLayoutColor(0f, 0f, 0f, 0.6f, "DeviceRGB"), shadow.Color);
        Assert.DoesNotContain(page.Images, image => image.Kind == PdfLayoutImageKind.TransparencyGroupFallback);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(converted.Html);
        XElement titleElement = Assert.Single(dom.Descendants(), element =>
            element.Name.LocalName == "span" && element.Value.Contains("Shadowed title", StringComparison.Ordinal));
        Assert.True(HasClass(titleElement, "pdf-text-shadow"));
        string style = Assert.IsType<XAttribute>(titleElement.Attribute("style")).Value;
        Assert.Contains("--pdf-text-shadow-x:", style, StringComparison.Ordinal);
        Assert.Contains("--pdf-text-shadow-y:", style, StringComparison.Ordinal);
        Assert.Contains("--pdf-text-shadow-blur:", style, StringComparison.Ordinal);
        Assert.Contains("--pdf-text-shadow-color:rgba(0,0,0,0.6)", style, StringComparison.Ordinal);
        Assert.Contains("filter: drop-shadow(", converted.Css, StringComparison.Ordinal);
        Assert.DoesNotContain("data-source-name=\"transparency-group\"", converted.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-path-index=", converted.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_UsesFixedLayoutFallbackForSpatialPages()
    {
        using PDDocument columnsDocument = Loader.LoadPDF(FixturePath("4PP-Highlighting.pdf"));
        PdfLayoutDocument columnsLayout = PdfLayoutExtractor.Extract(columnsDocument);
        PdfHtmlDocument columnsHtml = PdfHtmlConverter.Convert(columnsLayout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument columnsDom = ParseHtml(columnsHtml.Html);
        XElement columnsGrid = Assert.Single(ElementsByClass(columnsDom, "pdf-semantic-line-grid"));
        XElement[] gridRows = columnsGrid.Descendants()
            .Where(element => HasClass(element, "pdf-semantic-line-grid-row"))
            .ToArray();
        Assert.Equal(84, gridRows.Length);
        Assert.All(gridRows, row => Assert.Equal(2, row.Descendants()
            .Count(element => HasClass(element, "pdf-semantic-line-grid-cell"))));
        XElement[] marks = columnsGrid.Descendants("mark").ToArray();
        Assert.Equal(16, marks.Length);
        Assert.All(marks, mark =>
        {
            Assert.True(HasClass(mark, "pdf-semantic-mark"));
            Dictionary<string, string> style = ParseStyle(mark.Attribute("style")?.Value ?? "");
            Assert.Equal("rgba(255,255,0,1)", style["--pdf-semantic-mark-background"]);
            Assert.DoesNotContain("position", style.Keys);
        });
        Assert.Equal(152, columnsGrid.Descendants()
            .Count(element => HasClass(element, "pdf-semantic-line-grid-cell") && !element.Descendants("mark").Any()));
        Assert.Empty(ElementsByClass(columnsDom, "pdf-semantic-layout-fallback-page"));
        Assert.Contains(".pdf-semantic-line-grid", columnsHtml.Css, StringComparison.Ordinal);
        Assert.Contains("mark.pdf-semantic-mark", columnsHtml.Css, StringComparison.Ordinal);

        using PDDocument staggeredColumnsDocument = CreateTextDocument("""
            BT
            /F1 10 Tf
            72 700 Td
            (left 01) Tj
            0 -14 Td (left 02) Tj
            0 -14 Td (left 03) Tj
            0 -14 Td (left 04) Tj
            0 -14 Td (left 05) Tj
            0 -14 Td (left 06) Tj
            0 -14 Td (left 07) Tj
            0 -14 Td (left 08) Tj
            0 -14 Td (left 09) Tj
            0 -14 Td (left 10) Tj
            0 -14 Td (left 11) Tj
            0 -14 Td (left 12) Tj
            ET
            BT
            /F1 10 Tf
            330 665 Td
            (right 01) Tj
            0 -14 Td (right 02) Tj
            0 -14 Td (right 03) Tj
            0 -14 Td (right 04) Tj
            0 -14 Td (right 05) Tj
            0 -14 Td (right 06) Tj
            0 -14 Td (right 07) Tj
            0 -14 Td (right 08) Tj
            0 -14 Td (right 09) Tj
            0 -14 Td (right 10) Tj
            0 -14 Td (right 11) Tj
            0 -14 Td (right 12) Tj
            ET
            """);
        PdfLayoutDocument staggeredColumnsLayout = PdfLayoutExtractor.Extract(staggeredColumnsDocument);
        PdfHtmlDocument staggeredColumnsHtml = PdfHtmlConverter.Convert(staggeredColumnsLayout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument staggeredColumnsDom = ParseHtml(staggeredColumnsHtml.Html);
        Assert.Equal(2, ElementsByClass(staggeredColumnsDom, "pdf-semantic-column").Count());
        Assert.Equal(24, ElementsByClass(staggeredColumnsDom, "pdf-semantic-column-run").Count());
        Assert.Empty(ElementsByClass(staggeredColumnsDom, "pdf-semantic-layout-fallback-page"));
        Assert.Contains(".pdf-semantic-columns", staggeredColumnsHtml.Css, StringComparison.Ordinal);

        using PDDocument formDocument = Loader.LoadPDF(FixturePath("Acroform-PDFBOX-2333.pdf"));
        PdfLayoutDocument formLayout = PdfLayoutExtractor.Extract(formDocument, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfHtmlDocument formHtml = PdfHtmlConverter.Convert(formLayout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument formDom = ParseHtml(formHtml.Html);
        XElement formFallback = Assert.Single(ElementsByClass(formDom, "pdf-semantic-layout-fallback-page"));
        Assert.Equal(formLayout.Pages[0].Images.Count,
            formFallback.Descendants().Count(element => HasClass(element, "pdf-image")));
        Assert.Equal(formLayout.Pages[0].FormControls.Count, formFallback.Descendants()
            .Count(element => HasClass(element, "pdf-form-control")));

        using PDDocument sparseDocument = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (Title) Tj
            ET
            BT
            /F1 12 Tf
            285 650 Td
            (Placed expression) Tj
            ET
            """);
        PdfLayoutDocument sparseLayout = PdfLayoutExtractor.Extract(sparseDocument);
        PdfHtmlDocument sparseHtml = PdfHtmlConverter.Convert(sparseLayout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument sparseDom = ParseHtml(sparseHtml.Html);
        XElement sparseFallback = Assert.Single(ElementsByClass(sparseDom, "pdf-semantic-layout-fallback-page"));
        Assert.Equal(sparseLayout.Pages[0].Runs.Count, sparseFallback.Descendants()
            .Count(element => HasClass(element, "pdf-text-run")));
    }

    [Theory]
    [InlineData(PdfLayoutImageKind.XObject, true)]
    [InlineData(PdfLayoutImageKind.TransparencyGroupFallback, false)]
    [InlineData(PdfLayoutImageKind.ComplexArtworkFallback, false)]
    public void Convert_SemanticContinuousFlow_GraphicDensityCountsOnlySourceImages(
        PdfLayoutImageKind imageKind,
        bool expectsFixedLayoutFallback)
    {
        PdfLayoutDocument layout = CreateGraphicDensityLayoutFixture(imageKind);
        PdfLayoutPage page = Assert.Single(layout.Pages);
        Assert.Equal(2, page.Images.Count);
        Assert.Equal(8, page.Paths.Count);
        Assert.All(page.Images, image => Assert.Equal(imageKind, image.Kind));

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Equal(
            expectsFixedLayoutFallback,
            ElementsByClass(dom, "pdf-semantic-layout-fallback-page").Any());
        Assert.Equal(
            !expectsFixedLayoutFallback,
            ElementsByClass(dom, "pdf-semantic-continuous-flow").Any());
        Assert.Equal(
            2,
            dom.Descendants().Count(element => element.Name.LocalName ==
                (expectsFixedLayoutFallback ? "img" : "image")));
        Assert.Contains("Invoice item 01", dom.Root!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesTaggedGraphicBackdropPages()
    {
        using PDDocument document = CreateTaggedGraphicBackdropDocument();
        PdfLayoutDocument extracted = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutDocument layout = WithTaggedParagraphs(
            extracted,
            promoteFirstRunToHeading: true);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement fallbackPage = Assert.Single(
            ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.Single(
            fallbackPage.DescendantsAndSelf(),
            element => HasClass(element, "pdf-image"));
        Assert.Equal(
            extracted.Pages[0].Runs.Count,
            fallbackPage.DescendantsAndSelf().Count(element => HasClass(element, "pdf-text-run")));
        Assert.Contains("Tagged graphic cover", fallbackPage.Value, StringComparison.Ordinal);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-map-figure-page"));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_KeepsMapLabelsInsideBoundedFigure()
    {
        PdfLayoutDocument layout = CreateTaggedLabelledMapLayoutFixture();
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement mapFigure = Assert.Single(ElementsByClass(dom, "pdf-semantic-map-figure-page"));
        Assert.True(HasClass(mapFigure, "pdf-semantic-layout-fallback-page"));
        Assert.Equal("figure", mapFigure.Attribute("role")?.Value);
        Assert.Equal("Map or diagram", mapFigure.Attribute("aria-label")?.Value);
        Assert.Equal(
            layout.Pages[0].Runs.Count,
            mapFigure.Descendants().Count(element => HasClass(element, "pdf-text-run")));
        Assert.Contains("North trail", mapFigure.Value, StringComparison.Ordinal);
        Assert.Contains("Legend item 06", mapFigure.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(dom.Descendants(), element =>
            element.Name.LocalName is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "table");
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-figure"));

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1200, Height = 1200 }
        });
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);
        string[] nestedPagePresentation = await browserPage.EvaluateAsync<string[]>(
            """
            () => {
              const style = getComputedStyle(document.querySelector(".pdf-semantic-map-figure-page"));
              return [style.boxShadow, style.backgroundColor];
            }
            """);
        double[] geometry = await browserPage.EvaluateAsync<double[]>(
            """
            () => {
              const figure = document.querySelector(".pdf-semantic-map-figure-page");
              const main = document.querySelector(".pdf-semantic-document-flow");
              return [
                figure.getBoundingClientRect().height,
                main.getBoundingClientRect().height,
                document.documentElement.scrollHeight
              ];
            }
            """);

        double expectedPageHeight = layout.Pages[0].Height * 4d / 3d;
        Assert.Equal(["none", "rgba(0, 0, 0, 0)"], nestedPagePresentation);
        Assert.InRange(geometry[0], expectedPageHeight - 1, expectedPageHeight + 1);
        Assert.True(
            geometry[1] <= expectedPageHeight * 1.2d,
            $"continuous main height {geometry[1]:0.##} exceeded bounded map height {expectedPageHeight:0.##}");
        Assert.True(
            geometry[2] <= expectedPageHeight * 1.3d,
            $"continuous document height {geometry[2]:0.##} exceeded bounded map height {expectedPageHeight:0.##}");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_DoesNotTreatDenseTaggedProseAsMap()
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine(
                "Dense tagged article",
                72f,
                42f,
                220f,
                14f,
                "Helvetica-Bold")
        ];
        for (int index = 0; index < 24; index++)
        {
            lines.Add(CreateScientificFixtureLine(
                $"This ordinary paragraph line {index + 1:00} contains sustained prose for the reader.",
                72f,
                78f + index * 25f,
                468f));
        }

        PdfLayoutDocument layout = WithTaggedParagraphs(
            CreateSemanticHtmlFixture(
                lines,
                [CreateFilledRectanglePath(
                    54,
                    new PdfLayoutRectangle(0f, 0f, 612f, 792f),
                    new PdfLayoutColor(0.96f, 0.97f, 0.99f, 1f, "DeviceRGB"))]),
            promoteFirstRunToHeading: true);
        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-map-figure-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.Contains(dom.Descendants(), element =>
            element.Value.Contains("sustained prose for the reader", StringComparison.Ordinal));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsDenseNativeTableOutOfMapFallback()
    {
        PdfLayoutDocument layout = CreateDenseTableWithMapLikePathDensityFixture();
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement table = Assert.Single(
            semanticPage.Elements,
            static element => element.Kind == PdfSemanticElementKind.Table);
        Assert.NotNull(table.TableCaption);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        Assert.Single(dom.Descendants("table"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-map-figure-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsMapFallbackWhenLabelsResembleTable()
    {
        PdfLayoutDocument layout = CreateMapWithFalsePositiveTableFixture();
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement table = Assert.Single(
            semanticPage.Elements,
            static element => element.Kind == PdfSemanticElementKind.Table);
        Assert.Null(table.TaggedStructure);
        Assert.Null(table.TableCaption);
        Assert.True(table.TableRows.Count >= 3);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement mapFigure = Assert.Single(ElementsByClass(dom, "pdf-semantic-map-figure-page"));
        Assert.True(HasClass(mapFigure, "pdf-semantic-layout-fallback-page"));
        Assert.DoesNotContain(dom.Descendants(), element =>
            element.Name.LocalName is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "table");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_RendersCompactRecurringHeaderVectorGroup()
    {
        PdfLayoutDocument layout = CreateCompactHeaderGraphicLayoutFixture();
        PdfHtmlDocument document = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(document.Html);

        XElement pageHeader = Assert.Single(ElementsByClass(dom, "pdf-semantic-page-header"));
        XElement headerGraphic = Assert.Single(ElementsByClass(dom, "pdf-semantic-header-graphic"));
        Assert.Same(pageHeader, headerGraphic.Parent);
        Assert.Equal("Page header graphic", headerGraphic.Attribute("aria-label")?.Value);
        Assert.Equal("1", headerGraphic.Attribute("data-source-page")?.Value);
        Assert.Equal(3, headerGraphic.Descendants().Count(static element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null));
        XElement[] headerLines = ElementsByClass(dom, "pdf-semantic-page-header-line").ToArray();
        Assert.Equal(
            ["Raspberry Pi 4 Model B Datasheet", "Copyright Raspberry Pi (Trading) Ltd. 2024"],
            headerLines.Select(static line => line.Value).ToArray());
        Assert.All(headerLines, line => Assert.Same(pageHeader, line.Parent?.Parent));
        Dictionary<string, string> headerStyle = ParseStyle(pageHeader.Attribute("style")?.Value ?? "");
        Assert.Equal("0.5pt", headerStyle["--pdf-semantic-page-header-rule-width"]);
        Assert.Equal("rgba(0,0,0,1)", headerStyle["--pdf-semantic-page-header-rule-color"]);
        Assert.DoesNotContain(dom.Descendants("p"), element =>
            element.Value.Contains("Raspberry Pi 4 Model B Datasheet", StringComparison.Ordinal));
        string css = document.Css;
        Assert.Contains("border-bottom: var(--pdf-semantic-page-header-rule-width", css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-page-header-text", css, StringComparison.Ordinal);
        Assert.Contains("text-align: right", css, StringComparison.Ordinal);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.DoesNotContain(
            ElementsByClass(dom, "pdf-semantic-figure"),
            element => !HasClass(element, "pdf-semantic-header-graphic") &&
                element.Descendants().Any(path => path.Attribute("data-path-index") is not null));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_RendersUngroupedFallbackHeaderArtworkWithoutRule()
    {
        PdfLayoutRectangle fallbackBounds = new(42f, 28f, 32f, 34f);
        PdfLayoutImage fallback = new(
            0,
            "header-artwork-fallback",
            PdfLayoutImageKind.ComplexArtworkFallback,
            fallbackBounds,
            new PdfLayoutTransform(
                fallbackBounds.Width,
                0f,
                0f,
                fallbackBounds.Height,
                fallbackBounds.X,
                fallbackBounds.Y),
            32,
            34,
            8,
            "DeviceRGB",
            false,
            "complex-artwork");
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceGray");
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine("Nextgentel AS / Telio", 330f, 30f, 180f, 9f, "Arial-BoldMT"),
            CreateScientificFixtureLine("Postbox 3, 5861 Bergen", 330f, 42f, 150f, 8f, "ArialMT"),
            CreateScientificFixtureLine("Customer service: +47 98 70 21 01", 330f, 54f, 180f, 8f, "ArialMT"),
            CreateScientificFixtureLine("Invoice", 244f, 100f, 124f, 18f, "Arial-BoldMT")
        ];
        lines.AddRange(Enumerable.Range(0, 16).Select(index => CreateScientificFixtureLine(
            $"Semantic invoice body line {index + 1:00} keeps this page out of cover mode.",
            72f,
            140f + index * 18f,
            390f)));
        PdfLayoutPath[] paths =
        [
            CreateFilledRectanglePath(0, new PdfLayoutRectangle(73f, 34f, 12f, 24f), black),
            CreateFilledRectanglePath(1, new PdfLayoutRectangle(86f, 34f, 14f, 24f), black),
            CreateFilledRectanglePath(2, new PdfLayoutRectangle(101f, 34f, 18f, 24f), black)
        ];
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
            lines,
            paths,
            images: [fallback],
            imageAssets:
            [
                new PdfLayoutImageAsset(
                    fallback.AssetId,
                    "assets/images/header-artwork-fallback.png",
                    "image/png",
                    [137, 80, 78, 71])
            ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);
        XElement pageHeader = Assert.Single(ElementsByClass(dom, "pdf-semantic-page-header"));
        XElement graphic = Assert.Single(pageHeader.Elements(), element =>
            HasClass(element, "pdf-semantic-header-graphic"));
        Dictionary<string, string> style = ParseStyle(pageHeader.Attribute("style")?.Value ?? "");

        Assert.Equal("0pt", style["--pdf-semantic-page-header-rule-width"]);
        Assert.True(HasClass(pageHeader, "pdf-semantic-page-header-source-wide"));
        Assert.Contains("--pdf-semantic-page-header-source-width", style);
        Assert.Contains("--pdf-semantic-page-header-text-offset", style);
        XElement headerText = Assert.Single(pageHeader.DescendantsAndSelf(), element =>
            HasClass(element, "pdf-semantic-page-header-text"));
        Assert.True(HasClass(headerText, "pdf-semantic-page-header-text-align-left"));
        Assert.Single(graphic.Descendants(), static element => element.Name.LocalName == "image");
        Assert.Equal(2, graphic.Descendants().Count(static element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index") != null));
        Assert.Contains(ElementsByClass(dom, "pdf-semantic-page-header-line"), line =>
            line.Value == "Nextgentel AS / Telio");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesSpanningHeaderBeforeDetectedColumns()
    {
        using PDDocument document = CreateTwoColumnDocument(includeRuledTable: false);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-line-grid"));
        XElement spanning = Assert.Single(ElementsByClass(dom, "pdf-semantic-column-spanning"));
        Assert.Contains("Two-Column Guidance", spanning.Value, StringComparison.Ordinal);
        Assert.Contains("Spanning source header", spanning.Value, StringComparison.Ordinal);
        XElement[] spanningRuns = spanning.DescendantsAndSelf()
            .Where(element => HasClass(element, "pdf-semantic-column-spanning-run"))
            .ToArray();
        Assert.NotEmpty(spanningRuns);
        Assert.All(spanningRuns, run =>
        {
            string fontSize = ParseStyle(run.Attribute("style")?.Value ?? "")["font-size"];
            Assert.Matches(@"^\d+(?:\.\d+)?pt$", fontSize);
            Assert.True(ParsePoints(fontSize) > 0);
        });
        XElement[] columns = ElementsByClass(dom, "pdf-semantic-column").ToArray();
        Assert.Equal(2, columns.Length);
        Assert.Contains("Left body 01", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Left body 12", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Right body 01", columns[1].Value, StringComparison.Ordinal);
        Assert.True(
            dom.Root!.Value.IndexOf("Spanning source header", StringComparison.Ordinal) <
            dom.Root.Value.IndexOf("Left body 01", StringComparison.Ordinal));

        Dictionary<string, string> style = ParseStyle(
            Assert.Single(ElementsByClass(dom, "pdf-semantic-columns")).Attribute("style")?.Value ?? "");
        Assert.True(ParsePoints(style["--pdf-semantic-column-gap"]) >= 10f);
        Assert.True(ParsePoints(style["--pdf-semantic-column-left-width"]) >= 170f);
        Assert.True(ParsePoints(style["--pdf-semantic-column-right-width"]) >= 170f);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_UsesMeasuredThreeColumnGridInColumnMajorOrder()
    {
        using PDDocument document = CreateThreeColumnDocument(includeRuledTable: false);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-line-grid"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        XElement wrapper = Assert.Single(ElementsByClass(dom, "pdf-semantic-columns"));
        Assert.Equal("div", wrapper.Name.LocalName);
        Dictionary<string, string> style = ParseStyle(wrapper.Attribute("style")?.Value ?? "");
        Assert.Equal("3", style["--pdf-semantic-column-count"]);
        Assert.Contains("fr", style["--pdf-semantic-column-tracks"], StringComparison.Ordinal);

        float[] widths = Enumerable.Range(1, 3)
            .Select(index => ParsePoints(style[$"--pdf-semantic-column-width-{index}"]))
            .ToArray();
        float[] gutters = Enumerable.Range(1, 2)
            .Select(index => ParsePoints(style[$"--pdf-semantic-column-gutter-{index}"]))
            .ToArray();
        Assert.All(widths, width => Assert.True(width >= 90f));
        Assert.True(widths.Max() - widths.Min() >= 18f);
        Assert.All(gutters, gutter => Assert.True(gutter >= 18f));
        Assert.True(MathF.Abs(gutters[0] - gutters[1]) >= 4f);

        XElement spanning = Assert.Single(ElementsByClass(dom, "pdf-semantic-column-spanning"));
        Assert.Contains("Three-Column Field Notes", spanning.Value, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(dom.Root!.Value, Regex.Escape("Three-Column Field Notes")));

        XElement[] columns = ElementsByClass(dom, "pdf-semantic-column").ToArray();
        Assert.Equal(3, columns.Length);
        Assert.Contains("Alpha column 01", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Alpha column 14", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Middle column 01", columns[1].Value, StringComparison.Ordinal);
        Assert.Contains("Right column 14", columns[2].Value, StringComparison.Ordinal);
        Assert.True(dom.Root.Value.IndexOf("Alpha column 14", StringComparison.Ordinal) <
            dom.Root.Value.IndexOf("Middle column 01", StringComparison.Ordinal));
        Assert.True(dom.Root.Value.IndexOf("Middle column 14", StringComparison.Ordinal) <
            dom.Root.Value.IndexOf("Right column 01", StringComparison.Ordinal));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesTaggedTwoColumnElementOrder()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            CreateTaggedTwoColumnInstructionLayoutFixture(),
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            });
        XDocument dom = ParseHtml(html.Html);

        XElement grid = Assert.Single(ElementsByClass(dom, "pdf-semantic-authored-columns"));
        Assert.Equal("1", grid.Attribute("data-source-page")?.Value);
        Assert.Equal("2", grid.Attribute("data-column-count")?.Value);
        XElement[] columns = grid.Elements()
            .Where(static element => HasClass(element, "pdf-semantic-column"))
            .ToArray();
        Assert.Equal(2, columns.Length);
        XElement heading = Assert.Single(columns[0].Descendants("h2"));
        Assert.Equal("H2", heading.Attribute("data-pdf-structure-type")?.Value);
        Assert.Contains("Tagged two-column guidance", heading.Value, StringComparison.Ordinal);
        Assert.True(
            columns[0].Value.IndexOf("Left instruction 01", StringComparison.Ordinal) <
            columns[0].Value.IndexOf("Left instruction 14", StringComparison.Ordinal));
        Assert.True(
            columns[1].Value.IndexOf("Right instruction 01", StringComparison.Ordinal) <
            columns[1].Value.IndexOf("Right instruction 15", StringComparison.Ordinal));
        Assert.True(
            dom.Root!.Value.IndexOf("Left instruction 14", StringComparison.Ordinal) <
            dom.Root.Value.IndexOf("Right instruction 01", StringComparison.Ordinal));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_RendersTaggedTwoColumnGeometryInBrowser()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            CreateTaggedTwoColumnInstructionLayoutFixture(),
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            });
        XDocument dom = ParseHtml(html.Html);
        Dictionary<string, string> style = ParseStyle(
            Assert.Single(ElementsByClass(dom, "pdf-semantic-authored-columns"))
                .Attribute("style")?.Value ?? "");
        float expectedWidthRatio = ParsePoints(style["--pdf-semantic-column-width-2"]) /
            ParsePoints(style["--pdf-semantic-column-width-1"]);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 900 }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        ColumnGridRenderMetrics metrics = await ReadColumnGridRenderMetrics(page);
        Assert.Equal(2, metrics.ColumnCount);
        Assert.Equal(2, metrics.Lefts.Length);
        Assert.Equal(2, metrics.Rights.Length);
        Assert.Equal(2, metrics.Widths.Length);
        Assert.True(metrics.Widths[0] > 0);
        Assert.True(metrics.Widths[1] > 0);
        Assert.True(metrics.Lefts[0] >= metrics.GridLeft - 0.5);
        Assert.True(metrics.Rights[1] <= metrics.GridRight + 0.5);
        Assert.True(metrics.Rights[0] < metrics.Lefts[1]);
        AssertWithin(0.03f, expectedWidthRatio, (float)(metrics.Widths[1] / metrics.Widths[0]));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_RejectsRuledThreeBandTableAsColumns()
    {
        using PDDocument document = CreateThreeColumnDocument(includeRuledTable: true);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-columns"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_ReconcilesTaggedRuledThreeLaneGrid()
    {
        PdfLayoutDocument layout = WithTaggedParagraphs(
            CreateTaggedRuledThreeLaneLayoutFixture(),
            groupReceiptGuidance: true,
            groupRuledHeadings: true);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement grid = Assert.Single(ElementsByClass(dom, "pdf-semantic-ruled-grid"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-authored-columns"));
        Assert.Equal("ruled-grid", grid.Attribute("data-layout")?.Value);
        Assert.Equal("3", grid.Attribute("data-column-count")?.Value);
        Assert.Equal("3", grid.Attribute("data-source-border-count")?.Value);
        XElement[] cells = ElementsByClass(dom, "pdf-semantic-ruled-grid-cell").ToArray();
        Assert.Equal(6, cells.Length);
        Assert.Contains("List A heading", cells[0].Value, StringComparison.Ordinal);
        Assert.Contains("List B heading", cells[1].Value, StringComparison.Ordinal);
        Assert.Contains("List C heading", cells[2].Value, StringComparison.Ordinal);
        Assert.True(HasClass(cells[1], "pdf-semantic-ruled-grid-cell-shared-heading-right"));
        Assert.True(HasClass(cells[2], "pdf-semantic-ruled-grid-cell-shared-heading-left"));
        Assert.False(HasClass(cells[0], "pdf-semantic-ruled-grid-cell-shared-heading-right"));
        Assert.False(HasClass(cells[0], "pdf-semantic-ruled-grid-cell-shared-heading-left"));
        Assert.Equal(
            ParseStyle(cells[1].Attribute("style")?.Value ?? "")
                ["--pdf-semantic-ruled-shared-heading-height"],
            ParseStyle(cells[2].Attribute("style")?.Value ?? "")
                ["--pdf-semantic-ruled-shared-heading-height"]);
        XElement[] columnHeadings = cells
            .Take(3)
            .Select(static cell => cell.Elements().First())
            .ToArray();
        Assert.All(columnHeadings, static heading =>
        {
            Assert.True(HasClass(heading, "pdf-semantic-ruled-grid-column-heading"));
            Assert.True(HasClass(heading, "pdf-semantic-preserve-source-lines"));
            Assert.Equal(2, heading.Elements().Count(static element =>
                HasClass(element, "pdf-semantic-line")));
        });
        XElement listBBody = Assert.Single(cells[1].Elements(), static element =>
            HasClass(element, "pdf-semantic-ruled-grid-cell-body"));
        Assert.DoesNotContain("List B heading", listBBody.Value, StringComparison.Ordinal);
        Assert.Contains("List B primary content", listBBody.Value, StringComparison.Ordinal);
        Assert.Contains("List A receipt", cells[3].Value, StringComparison.Ordinal);
        Assert.Contains("List B receipt", cells[4].Value, StringComparison.Ordinal);
        Assert.Contains("List C receipt", cells[5].Value, StringComparison.Ordinal);

        XElement spanning = Assert.Single(ElementsByClass(dom, "pdf-semantic-ruled-grid-spanning"));
        Assert.Contains("Shared receipt guidance", spanning.Value, StringComparison.Ordinal);
        XElement preservedGuidance = Assert.Single(
            spanning.Descendants(),
            static element => HasClass(element, "pdf-semantic-preserve-source-lines"));
        Assert.Equal(3, preservedGuidance.Elements().Count(static element =>
            HasClass(element, "pdf-semantic-line")));
        Assert.Equal(
            [
                "Shared receipt guidance",
                "May be presented in place of a document listed above.",
                "For receipt validity dates, see the source guidance."
            ],
            preservedGuidance.Elements()
                .Where(static element => HasClass(element, "pdf-semantic-line"))
                .Select(static element => element.Value.Trim()));
        XElement[] connectors = ElementsByClass(dom, "pdf-semantic-ruled-grid-connector")
            .Where(static connector => !string.IsNullOrWhiteSpace(connector.Value))
            .ToArray();
        Assert.Equal(2, connectors.Length);
        Assert.Contains(connectors, static connector => connector.Value.Trim() == "OR");
        Assert.Contains(connectors, static connector => connector.Value.Trim() == "AND");
        Assert.All(connectors, static connector =>
            Assert.Equal("true", connector.Attribute("aria-hidden")?.Value));
        XElement ruleGroup = Assert.Single(ElementsByClass(dom, "pdf-semantic-page-rule-group"));
        Assert.Equal("top-rules", ruleGroup.Attribute("data-page-decoration")?.Value);
        Assert.Equal("2", ruleGroup.Attribute("data-rule-count")?.Value);
        XElement[] pageRules = ruleGroup
            .Descendants()
            .Where(static element => HasClass(element, "pdf-semantic-page-rule"))
            .ToArray();
        Assert.Equal(2, pageRules.Length);
        Assert.Equal(new[] { "207", "208" }, pageRules
            .Select(static rule => rule.Attribute("data-source-path-index")?.Value ?? "")
            .ToArray());
        Assert.All(pageRules, static rule => Assert.Equal("presentation", rule.Attribute("role")?.Value));
        Assert.Equal(6f, ParsePoints(ParseStyle(pageRules[0].Attribute("style")?.Value ?? "")
            ["--pdf-semantic-page-rule-thickness"]));
        Assert.Equal(0.72f, ParsePoints(ParseStyle(pageRules[1].Attribute("style")?.Value ?? "")
            ["--pdf-semantic-page-rule-thickness"]));
        XElement[] sourceSeparators = ElementsByClass(dom, "pdf-semantic-ruled-grid-source-separator")
            .ToArray();
        Assert.Equal(3, sourceSeparators.Length);
        Assert.All(sourceSeparators, static separator =>
            Assert.Equal("209", separator.Attribute("data-source-border-path-index")?.Value));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.Single(Regex.Matches(dom.Root!.Value, Regex.Escape("List A heading")));
        Assert.Single(Regex.Matches(dom.Root.Value, Regex.Escape("Shared receipt guidance")));
        XElement centeredLeadIn = Assert.Single(
            ElementsByClass(dom, "pdf-semantic-ruled-grid-lead-in"),
            static element => element.Value.Contains(
                "Centered lead-in first line",
                StringComparison.Ordinal));
        Assert.True(HasClass(centeredLeadIn, "pdf-semantic-preserve-source-lines"));
        Assert.Equal(2, centeredLeadIn.Elements().Count(static element =>
            HasClass(element, "pdf-semantic-line")));
        Assert.Equal(
            540f,
            ParsePoints(ParseStyle(centeredLeadIn.Attribute("style")?.Value ?? "")
                ["--pdf-semantic-ruled-grid-lead-in-width"]));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PrefersTaggedRuledGridOverMapHeuristic()
    {
        PdfLayoutDocument layout = WithTaggedParagraphs(
            CreateTaggedRuledThreeLaneLayoutFixture(includeMapLikePathDensity: true),
            groupReceiptGuidance: true,
            groupRuledHeadings: true);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        Assert.Single(ElementsByClass(dom, "pdf-semantic-ruled-grid"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-map-figure-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_RendersTaggedRuledGridGeometryInBrowser()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            WithTaggedParagraphs(
                CreateTaggedRuledThreeLaneLayoutFixture(),
                groupReceiptGuidance: true,
                groupRuledHeadings: true),
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            });
        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 1200 }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        double[] geometry = await page.EvaluateAsync<double[]>(
            """
            () => {
              const grid = document.querySelector(".pdf-semantic-ruled-grid");
              const cells = Array.from(grid.querySelectorAll(".pdf-semantic-ruled-grid-cell")).slice(0, 3);
              const spanning = grid.querySelector(".pdf-semantic-ruled-grid-spanning");
              const connectors = Array.from(grid.querySelectorAll(".pdf-semantic-ruled-grid-connector"));
              const orConnector = connectors.find(element => element.textContent.trim() === "OR");
              const andConnector = connectors.find(element => element.textContent.trim() === "AND");
              const listA = Array.from(cells[0].children)
                .find(element => element.textContent.includes("List A primary content"));
              const headings = cells.map(cell => cell.firstElementChild);
              const leadIn = document.querySelector(".pdf-semantic-ruled-grid-lead-in.pdf-semantic-preserve-source-lines");
              const boxes = [
                grid,
                ...cells,
                spanning,
                orConnector,
                andConnector,
                listA,
                ...headings,
                leadIn
              ]
                .map(element => element.getBoundingClientRect());
              return boxes.flatMap(box => [box.left, box.right, box.top, box.bottom]);
            }
            """);
        Assert.Equal(48, geometry.Length);
        (double Left, double Right, double Top, double Bottom) Box(int index) =>
            (geometry[index * 4], geometry[index * 4 + 1], geometry[index * 4 + 2], geometry[index * 4 + 3]);

        var grid = Box(0);
        var listAColumn = Box(1);
        var listBColumn = Box(2);
        var listCColumn = Box(3);
        var spanning = Box(4);
        var orConnector = Box(5);
        var andConnector = Box(6);
        var listAText = Box(7);
        var listAHeading = Box(8);
        var listBHeading = Box(9);
        var listCHeading = Box(10);
        var centeredLeadIn = Box(11);
        Assert.InRange(Math.Abs(listAColumn.Left - grid.Left), 0d, 2d);
        Assert.True(listAColumn.Right < listBColumn.Left);
        Assert.True(listBColumn.Right <= listCColumn.Left + 1d);
        Assert.InRange(Math.Abs(listCColumn.Right - grid.Right), 0d, 2d);
        Assert.InRange(orConnector.Left + (orConnector.Right - orConnector.Left) / 2d,
            listAColumn.Right,
            listBColumn.Left);
        Assert.InRange(andConnector.Left + (andConnector.Right - andConnector.Left) / 2d,
            listBColumn.Right - 1d,
            listCColumn.Left + 1d);
        Assert.InRange(Math.Abs(spanning.Left - grid.Left), 0d, 2d);
        Assert.InRange(Math.Abs(spanning.Right - grid.Right), 0d, 2d);
        Assert.InRange(listAText.Left, listAColumn.Left, listAColumn.Right);
        Assert.InRange(listAText.Right, listAColumn.Left, listAColumn.Right);
        Assert.InRange(Math.Abs(listAHeading.Bottom - listBHeading.Bottom), 0d, 1d);
        Assert.InRange(Math.Abs(listBHeading.Bottom - listCHeading.Bottom), 0d, 1d);
        Assert.InRange(
            Math.Abs(
                centeredLeadIn.Left + (centeredLeadIn.Right - centeredLeadIn.Left) / 2d -
                (grid.Left + (grid.Right - grid.Left) / 2d)),
            0d,
            2d);
        Assert.InRange(centeredLeadIn.Right - centeredLeadIn.Left, 719d, 721d);
        string[] headingAlignments = await page.EvaluateAsync<string[]>(
            """
            () => Array.from(
              document.querySelectorAll(".pdf-semantic-ruled-grid-column-heading"),
              heading => getComputedStyle(heading).textAlign
            )
            """);
        Assert.Equal(3, headingAlignments.Length);
        Assert.All(headingAlignments, static alignment => Assert.Equal("center", alignment));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_RendersResponsiveMeasuredThreeColumnGeometry()
    {
        using PDDocument document = CreateThreeColumnDocument(includeRuledTable: false);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);
        Dictionary<string, string> style = ParseStyle(
            Assert.Single(ElementsByClass(dom, "pdf-semantic-columns")).Attribute("style")?.Value ?? "");
        float expectedWidthRatio = ParsePoints(style["--pdf-semantic-column-width-2"]) /
            ParsePoints(style["--pdf-semantic-column-width-1"]);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 1200 }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        ColumnGridRenderMetrics desktop = await ReadColumnGridRenderMetrics(page);
        await page.SetViewportSizeAsync(420, 1200);
        ColumnGridRenderMetrics narrow = await ReadColumnGridRenderMetrics(page);

        AssertColumnGridGeometry(desktop);
        AssertColumnGridGeometry(narrow);
        AssertWithin(0.03f, expectedWidthRatio, (float)(desktop.Widths[1] / desktop.Widths[0]));
        AssertWithin(0.03f, expectedWidthRatio, (float)(narrow.Widths[1] / narrow.Widths[0]));
        Assert.True(narrow.GridWidth < desktop.GridWidth);
        Assert.True(narrow.GridRight <= 420.5);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesMixedDiagramAndTextRegions()
    {
        PdfLayoutDocument layout = CreateMixedDiagramAndTextLayoutFixture();
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement grid = Assert.Single(ElementsByClass(dom, "pdf-semantic-mixed-regions"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-authored-columns"));
        Assert.Equal("1", grid.Attribute("data-source-page")?.Value);
        XElement[] columns = grid.Elements()
            .Where(element => HasClass(element, "pdf-semantic-column"))
            .ToArray();
        Assert.Equal(2, columns.Length);
        XElement figure = Assert.Single(columns[0].Elements(), element =>
            HasClass(element, "pdf-semantic-mixed-region-figure"));
        Assert.Contains("LOOP CORE", figure.Attribute("aria-label")?.Value, StringComparison.Ordinal);
        Assert.Contains("DELTA RIDGE", figure.Attribute("aria-label")?.Value, StringComparison.Ordinal);
        Assert.Contains(figure.Descendants(), static element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index")?.Value == "43");
        Assert.Contains(figure.Descendants("text"), element => element.Value == "ARCH FLOW");
        Assert.DoesNotContain("Instruction row", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Instruction row 01", columns[1].Value, StringComparison.Ordinal);
        Assert.Contains("Instruction row 18", columns[1].Value, StringComparison.Ordinal);
        Assert.True(
            grid.Descendants().ToList().IndexOf(figure) <
            grid.Descendants().ToList().FindIndex(element =>
                element.Value.Contains("Instruction row 01", StringComparison.Ordinal)));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesMixedRegionsWithAuthoredStructure()
    {
        PdfLayoutDocument layout = WithTaggedParagraphs(CreateMixedDiagramAndTextLayoutFixture());
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement grid = Assert.Single(ElementsByClass(dom, "pdf-semantic-mixed-regions"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-authored-columns"));
        XElement[] columns = grid.Elements()
            .Where(element => HasClass(element, "pdf-semantic-column"))
            .ToArray();
        Assert.Equal(2, columns.Length);
        Assert.Contains("LOOP CORE", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Instruction row 01", columns[1].Value, StringComparison.Ordinal);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public async Task Convert_UnetPageTwo_KeepsLabelsAndCaptionWithFigure()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("arxiv-unet-page-2-issue-19.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeLinks = false
        });
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement captionElement = Assert.Single(
            semanticPage.Elements,
            element => element.Text.StartsWith("Fig. 1.", StringComparison.Ordinal));
        Assert.Equal(4, captionElement.Lines.Count);
        Assert.DoesNotContain("as input", captionElement.Text, StringComparison.Ordinal);
        PdfSemanticElement sourceProse = Assert.Single(
            semanticPage.Elements,
            element => element.Text.Contains("as input. First", StringComparison.Ordinal));
        Assert.All(sourceProse.Lines, line => Assert.True(
            MathF.Abs(line.Direction) < 0.01f,
            $"{line.Direction:0.###}: {line.Text}"));

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement figure = Assert.Single(
            dom.Descendants("figure"),
            element => element.Attribute("data-source-page")?.Value == "1");
        XElement caption = Assert.Single(figure.Elements("figcaption"));
        Assert.StartsWith("Fig. 1. U-net architecture", caption.Value, StringComparison.Ordinal);
        Assert.Contains(figure.Descendants("text"), element => element.Value == "input");
        Assert.Contains(figure.Descendants("text"), element => element.Value == "output");
        Assert.Contains(figure.Descendants("text"), element =>
            element.Value.Contains("conv 3x3, ReLU", StringComparison.Ordinal));
        Assert.Contains(figure.Descendants("text"), element => element.Value == "128");
        Assert.Contains(figure.Descendants("text"), element => element.Value == "2");

        XElement prose = Assert.Single(
            dom.Descendants("p"),
            element => element.Value.StartsWith("as input. First, this network", StringComparison.Ordinal));
        Assert.DoesNotContain("390 x 390", prose.Value, StringComparison.Ordinal);
        List<XElement> readingOrder = dom.Descendants().ToList();
        Assert.True(readingOrder.IndexOf(figure) < readingOrder.IndexOf(prose));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-page-artifacts"));

        using TempDirectory tempDirectory = new();
        converted.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 1200 }
        });
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        double[] geometry = await browserPage.EvaluateAsync<double[]>(
            """
            () => {
              const figure = document.querySelector("figure[data-source-page='1']");
              const svg = figure.querySelector("svg");
              const caption = figure.querySelector("figcaption");
              const prose = Array.from(document.querySelectorAll("p"))
                .find(element => element.textContent.startsWith("as input. First, this network"));
              const labels = Array.from(svg.querySelectorAll("text"))
                .filter(element => element.textContent === "input" || element.textContent === "output");
              const figureBox = figure.getBoundingClientRect();
              const svgBox = svg.getBoundingClientRect();
              const captionBox = caption.getBoundingClientRect();
              const proseBox = prose.getBoundingClientRect();
              const labelBoxes = labels.map(element => element.getBoundingClientRect());
              return [
                svgBox.left,
                svgBox.right,
                svgBox.bottom,
                captionBox.top,
                figureBox.bottom,
                proseBox.top,
                Math.min(...labelBoxes.map(box => box.left)),
                Math.max(...labelBoxes.map(box => box.right))
              ];
            }
            """);

        Assert.True(geometry[3] >= geometry[2] - 1);
        Assert.True(geometry[5] >= geometry[4] - 1);
        Assert.True(geometry[6] >= geometry[0] - 1);
        Assert.True(geometry[7] <= geometry[1] + 1);
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_RendersCompactNonOverlappingMixedRegions()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            CreateMixedDiagramAndTextLayoutFixture(),
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            });
        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 1200 }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        MixedRegionRenderMetrics metrics = await page.EvaluateAsync<MixedRegionRenderMetrics>(
            """
            () => {
              const grid = document.querySelector(".pdf-semantic-mixed-regions");
              const columns = Array.from(grid.querySelectorAll(":scope > .pdf-semantic-column"));
              const figure = grid.querySelector(".pdf-semantic-mixed-region-figure");
              const instruction = Array.from(columns[1].querySelectorAll(".pdf-semantic-column-run"))
                .find(element => element.textContent.includes("Instruction row 01"));
              const gridBox = grid.getBoundingClientRect();
              const leftBox = columns[0].getBoundingClientRect();
              const rightBox = columns[1].getBoundingClientRect();
              const figureBox = figure.getBoundingClientRect();
              const instructionBox = instruction.getBoundingClientRect();
              return {
                gridHeight: gridBox.height,
                gridLeft: gridBox.left,
                gridRight: gridBox.right,
                leftRight: leftBox.right,
                rightLeft: rightBox.left,
                figureLeft: figureBox.left,
                figureRight: figureBox.right,
                figureTop: figureBox.top,
                figureBottom: figureBox.bottom,
                instructionLeft: instructionBox.left,
                instructionTop: instructionBox.top
              };
            }
            """);

        Assert.True(metrics.GridHeight < 800);
        Assert.True(metrics.FigureLeft >= metrics.GridLeft - 0.5);
        Assert.True(metrics.FigureRight <= metrics.LeftRight + 0.5);
        Assert.True(metrics.LeftRight < metrics.RightLeft);
        Assert.True(metrics.FigureRight < metrics.InstructionLeft);
        Assert.True(metrics.FigureTop <= metrics.InstructionTop + 24);
        Assert.True(metrics.FigureBottom > metrics.InstructionTop + 300);
        Assert.True(metrics.GridRight <= 1000.5);
    }

    [Fact]
    public void Convert_SemanticTwoColumnRule_RemainsVectorAndIsNotPromoted()
    {
        PdfLayoutDocument layout = CreateSideBySideSemanticRuleLayoutFixture();
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        Assert.DoesNotContain(semanticPage.Elements, static element =>
            element.Kind == PdfSemanticElementKind.ThematicBreak);

        PdfHtmlDocument continuous = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument continuousDom = ParseHtml(continuous.Html);
        Assert.Equal(2, ElementsByClass(continuousDom, "pdf-semantic-column").Count());
        Assert.Empty(continuousDom.Descendants("hr"));

        PdfHtmlDocument fixedPages = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.FixedPages
        });
        XDocument fixedDom = ParseHtml(fixedPages.Html);
        Assert.Empty(fixedDom.Descendants("hr"));
        XElement sourceRule = Assert.Single(fixedDom.Descendants(), element =>
            element.Name.LocalName == "path" &&
            element.Attribute("data-path-index")?.Value == "11");
        Assert.Equal("none", sourceRule.Attribute("fill")?.Value);
        Assert.NotNull(sourceRule.Attribute("stroke"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesOrderedListInsideDetectedColumn()
    {
        using PDDocument document = CreateTwoColumnDocumentWithOrderedList();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticList semanticList = Assert.IsType<PdfSemanticList>(Assert.Single(
            semanticPage.Elements,
            static element => element.Kind == PdfSemanticElementKind.List).SemanticList);
        Assert.Equal(PdfSemanticListKind.Ordered, semanticList.Kind);
        Assert.Equal(3, semanticList.Items.Count);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement[] columns = ElementsByClass(dom, "pdf-semantic-column").ToArray();
        Assert.Equal(2, columns.Length);
        XElement list = Assert.Single(columns[0].Descendants("ol"));
        Assert.Equal(
            ["First certification step", "Second certification step", "Third certification step"],
            list.Elements("li").Select(static item => item.Value.Trim()).ToArray());
        Assert.Empty(columns[1].Descendants("ol"));
        Assert.Contains("Right body 12", columns[1].Value, StringComparison.Ordinal);
        Assert.Single(ElementsByClass(dom, "pdf-semantic-column-block"));
        Assert.Equal(24, columns
            .SelectMany(static column => column.Descendants())
            .Count(static element => HasClass(element, "pdf-semantic-column-run")));
        Assert.Single(Regex.Matches(html.Html, "First certification step").Cast<Match>());
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_DoesNotPromoteListWhoseSourceLinesCrossColumns()
    {
        using PDDocument document = CreateTwoColumnDocumentWithOrderedList(includeCrossColumnText: true);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        Assert.Contains(semanticPage.Elements, static element => element.Kind == PdfSemanticElementKind.List);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement[] columns = ElementsByClass(dom, "pdf-semantic-column").ToArray();
        Assert.Equal(2, columns.Length);
        Assert.Empty(columns.SelectMany(static column => column.Descendants("ol")));
        Assert.Contains("1. First certification instruction reaches near gutter", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Right list note 1", columns[1].Value, StringComparison.Ordinal);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-column-block"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_DetectsColumnsAroundTableConfinedToOneColumn()
    {
        using PDDocument document = CreateTwoColumnDocument(includeRuledTable: true);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        Assert.Contains(semanticPage.Elements, element => element.Kind == PdfSemanticElementKind.Table);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        XElement[] columns = ElementsByClass(dom, "pdf-semantic-column").ToArray();
        Assert.Equal(2, columns.Length);
        XElement table = Assert.Single(columns[0].Descendants("table"));
        Assert.True(HasClass(table, "pdf-semantic-table"));
        Assert.Contains(table.Descendants(), element =>
            HasClass(element, "pdf-semantic-table-cell-border-top") ||
            HasClass(element, "pdf-semantic-table-cell-border-right") ||
            HasClass(element, "pdf-semantic-table-cell-border-bottom") ||
            HasClass(element, "pdf-semantic-table-cell-border-left"));
        Assert.Empty(columns[1].Descendants("table"));
        Assert.Contains("Table A1", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Table B3", columns[0].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Table A1", columns[1].Value, StringComparison.Ordinal);
        Assert.Contains("Right body 12", columns[1].Value, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(dom.Root!.Value, Regex.Escape("Table A1")));
        Assert.Single(Regex.Matches(dom.Root.Value, Regex.Escape("Table B3")));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_AllowsIndependentSideBySideRuledTables()
    {
        using PDDocument document = CreateTwoColumnDocument(RuledTableLayout.SideBySide);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement spanningTable = Assert.Single(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Table &&
            element.Bounds.X < layout.Pages[0].Width / 2f &&
            element.Bounds.Right > layout.Pages[0].Width / 2f);
        PdfLayoutPath headerRule = Assert.Single(layout.Pages[0].Paths, path =>
            path.IsStroked &&
            path.Bounds.X < layout.Pages[0].Width / 2f &&
            path.Bounds.Right > layout.Pages[0].Width / 2f);
        Assert.True(headerRule.Bounds.Bottom < spanningTable.Bounds.Y);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement[] columns = ElementsByClass(dom, "pdf-semantic-column").ToArray();
        Assert.Equal(2, columns.Length);
        XElement leftTable = Assert.Single(columns[0].Descendants("table"));
        XElement rightTable = Assert.Single(columns[1].Descendants("table"));
        Assert.True(HasClass(leftTable, "pdf-semantic-table"));
        Assert.True(HasClass(rightTable, "pdf-semantic-table"));
        Assert.Contains(leftTable.Descendants(), element =>
            HasClass(element, "pdf-semantic-table-cell-border-left") ||
            HasClass(element, "pdf-semantic-table-cell-border-right"));
        Assert.Contains(rightTable.Descendants(), element =>
            HasClass(element, "pdf-semantic-table-cell-border-left") ||
            HasClass(element, "pdf-semantic-table-cell-border-right"));
        Assert.Contains("Left A1", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Left C3", columns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Right A1", columns[1].Value, StringComparison.Ordinal);
        Assert.Contains("Right C3", columns[1].Value, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(dom.Root!.Value, Regex.Escape("Left A1")));
        Assert.Single(Regex.Matches(dom.Root.Value, Regex.Escape("Right C3")));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesSemanticTableWhenRulesCrossGutter()
    {
        using PDDocument document = CreateTwoColumnDocument(RuledTableLayout.FullWidth);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement spanningTable = Assert.Single(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Table &&
            element.Bounds.X < layout.Pages[0].Width / 2f &&
            element.Bounds.Right > layout.Pages[0].Width / 2f);
        Assert.True(layout.Pages[0].Paths.Count(path =>
            path.IsStroked &&
            path.Bounds.X < layout.Pages[0].Width / 2f &&
            path.Bounds.Right > layout.Pages[0].Width / 2f &&
            path.Bounds.Bottom >= spanningTable.Bounds.Y - 2f &&
            path.Bounds.Y <= spanningTable.Bounds.Bottom + 2f) >= 2);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-columns"));
        XElement table = Assert.Single(ElementsByClass(dom, "pdf-semantic-table"));
        Assert.Contains("Full A1", table.Value, StringComparison.Ordinal);
        Assert.Contains("Full C3", table.Value, StringComparison.Ordinal);
        Assert.Contains(table.Descendants(), element =>
            HasClass(element, "pdf-semantic-table-cell-border-top") ||
            HasClass(element, "pdf-semantic-table-cell-border-bottom"));
        Assert.Single(Regex.Matches(dom.Root!.Value, Regex.Escape("Full A1")));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_RotatedImagePageIsNotBlank()
    {
        using PDDocument document = CreateRotatedCroppedImageDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument html = ParseHtml(converted.Html);

        Assert.Single(Assert.Single(layout.Pages).Images);
        Assert.DoesNotContain(layout.Diagnostics, diagnostic => diagnostic.Code == "image-rotation-unsupported");
        Assert.Single(converted.Assets);
        Assert.Single(ElementsByClass(html, "pdf-image"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_HidesCoLocatedOcrTextOverFullPageScan()
    {
        using PDDocument document = CreateScanImageWithTextDocument(paintText: false, imageWidth: 612, imageHeight: 792);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfLayoutPage page = Assert.Single(layout.Pages);
        Assert.Single(page.Images);
        Assert.NotEmpty(page.Glyphs);
        Assert.All(page.Glyphs.Where(glyph => !string.IsNullOrWhiteSpace(glyph.Text)), glyph => Assert.False(glyph.IsPainted));

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement scanPage = Assert.Single(ElementsByClass(dom, "pdf-ocr-scan-page"));
        Assert.Single(scanPage.Descendants(), element => HasClass(element, "pdf-image"));
        XElement[] ocrRuns = scanPage.Descendants()
            .Where(element => HasClass(element, "pdf-ocr-text-run"))
            .ToArray();
        Assert.NotEmpty(ocrRuns);
        Assert.All(ocrRuns, run => Assert.False(string.IsNullOrWhiteSpace(run.Attribute("aria-label")?.Value)));
        Assert.Contains("Searchable OCR text", scanPage.Value, StringComparison.Ordinal);
        Assert.Contains(".pdf-ocr-text-run", converted.Css, StringComparison.Ordinal);
        Assert.Contains("opacity: 0", converted.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_DoesNotHideOcrTextWhenImageIsNotPageDominant()
    {
        using PDDocument document = CreateScanImageWithTextDocument(paintText: false, imageWidth: 500, imageHeight: 650);
        PdfHtmlDocument converted = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        }), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-ocr-scan-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-ocr-text-run"));
        Assert.Contains("Searchable OCR text", converted.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_DoesNotHideBornDigitalTextAroundImages()
    {
        using PDDocument document = CreateSideBySideImageDocument(includeCaption: true, clipSecondImage: false);
        PdfHtmlDocument converted = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        }), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-ocr-scan-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-ocr-text-run"));
        Assert.Contains("Body line 1 keeps semantic flow active", converted.Html, StringComparison.Ordinal);
        XElement figure = Assert.Single(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.Equal(2, figure.Descendants().Count(element => element.Name.LocalName == "image"));
    }

    [Fact]
    public void Convert_SemanticContinuousFixedFallback_PreservesPositionedWordBoundaries()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 10 Tf
            72 650 Td
            [(Justified) -250 (prose) -250 (keeps) -250 (boundaries.)] TJ
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        Assert.Equal("Justifiedprosekeepsboundaries.", Assert.Single(layout.Pages[0].Runs).Text);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });

        XDocument html = ParseHtml(converted.Html);
        Assert.Single(ElementsByClass(html, "pdf-semantic-layout-fallback-page"));
        Assert.Contains("Justified prose keeps boundaries.", converted.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Justifiedprose", converted.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticArabic_EmitsLogicalTextAndRtlDirectionForFlowAndFixedFallback()
    {
        PdfHtmlOptions options = new()
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        };

        XDocument flow = ParseHtml(PdfHtmlConverter.Convert(CreateArabicVisualOrderLayout(2f), options).Html);
        XElement flowElement = Assert.Single(ElementsByClass(flow, "pdf-semantic-element"), element =>
            element.Attribute("dir")?.Value == "rtl");
        Assert.Contains("منظومة الأمم المتحدة", flowElement.Value, StringComparison.Ordinal);
        Assert.True(HasClass(flowElement, "pdf-text-rtl"));

        XDocument fixedFallback = ParseHtml(PdfHtmlConverter.Convert(CreateArabicVisualOrderLayout(80f), options).Html);
        Assert.Single(ElementsByClass(fixedFallback, "pdf-semantic-layout-fallback-page"));
        XElement fixedRun = Assert.Single(ElementsByClass(fixedFallback, "pdf-text-run"));
        Assert.Equal("rtl", fixedRun.Attribute("dir")?.Value);
        Assert.True(HasClass(fixedRun, "pdf-text-rtl"));
        Assert.Contains("منظومة الأمم المتحدة", fixedRun.Value, StringComparison.Ordinal);
        XElement svgText = Assert.Single(fixedRun.Descendants(), element => element.Name.LocalName == "text");
        Assert.Equal("rtl", svgText.Attribute("direction")?.Value);
        Assert.Equal("start", svgText.Attribute("text-anchor")?.Value);
        Assert.Equal("134", svgText.Attribute("textLength")?.Value);
        Assert.Equal("0 0 134 12", svgText.Parent?.Attribute("viewBox")?.Value);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_UsesFixedLayoutForFullPageVectorBackdrops()
    {
        using PDDocument document = CreateTextDocument("""
            q
            0.95 0.82 0.25 rg
            0 0 612 792 re
            f
            Q
            BT
            /F1 10 Tf
            72 750 Td
            (Backdrop layout line 01) Tj
            0 -20 Td (Backdrop layout line 02) Tj
            0 -20 Td (Backdrop layout line 03) Tj
            0 -20 Td (Backdrop layout line 04) Tj
            0 -20 Td (Backdrop layout line 05) Tj
            0 -20 Td (Backdrop layout line 06) Tj
            0 -20 Td (Backdrop layout line 07) Tj
            0 -20 Td (Backdrop layout line 08) Tj
            0 -20 Td (Backdrop layout line 09) Tj
            0 -20 Td (Backdrop layout line 10) Tj
            0 -20 Td (Backdrop layout line 11) Tj
            0 -20 Td (Backdrop layout line 12) Tj
            0 -20 Td (Backdrop layout line 13) Tj
            0 -20 Td (Backdrop layout line 14) Tj
            0 -20 Td (Backdrop layout line 15) Tj
            0 -20 Td (Backdrop layout line 16) Tj
            0 -20 Td (Backdrop layout line 17) Tj
            0 -20 Td (Backdrop layout line 18) Tj
            0 -20 Td (Backdrop layout line 19) Tj
            0 -20 Td (Backdrop layout line 20) Tj
            ET
            """);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Single(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesAnnotationAndAutomaticTextLinks()
    {
        using PDDocument annotationDocument = CreateLinkedTextDocument(textY: 760);
        PdfHtmlDocument annotationHtml = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(annotationDocument), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument annotationDom = ParseHtml(annotationHtml.Html);

        XElement annotationLink = Assert.Single(ElementsByClass(annotationDom, "pdf-semantic-link"));
        Assert.Equal("https://example.com/pdfbox", annotationLink.Attribute("href")?.Value);
        Assert.Equal("uri", annotationLink.Attribute("data-link-kind")?.Value);
        Assert.Empty(ElementsByClass(annotationDom, "pdf-link-overlay"));

        using PDDocument automaticDocument = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 760 Td
            (Contact hello@example.com or https://example.com/pdfbox.) Tj
            ET
            """);
        PdfHtmlDocument automaticHtml = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(automaticDocument), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument automaticDom = ParseHtml(automaticHtml.Html);

        Assert.Contains(automaticDom.Descendants("a"), link =>
            link.Attribute("href")?.Value == "mailto:hello@example.com");
        Assert.Contains(automaticDom.Descendants("a"), link =>
            link.Attribute("href")?.Value == "https://example.com/pdfbox");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsOneLinkedBibliographyAcrossPageBreaks()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(CreateBibliographyLayoutFixture(), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement bibliography = Assert.Single(ElementsByClass(dom, "pdf-semantic-bibliography"));
        Assert.Equal("References", bibliography.Attribute("aria-label")?.Value);
        Assert.Equal("bracketed-number", bibliography.Attribute("data-marker-kind")?.Value);
        Assert.Equal("3", bibliography.Attribute("start")?.Value);
        Assert.Contains("content: \"[\" counter(list-item) \"] \"", html.Css, StringComparison.Ordinal);
        XElement[] items = bibliography.Elements("li").ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal("cite.Lovelace2020", items[0].Attribute("id")?.Value);
        Assert.Equal("cite.Noether2022", items[1].Attribute("id")?.Value);
        Assert.Equal("5", items[1].Attribute("value")?.Value);
        Assert.All(items, item =>
        {
            Assert.True(HasClass(item, "pdf-font-times-roman"));
            Assert.True(HasClass(item, "pdf-font-size-10"));
            Assert.True(HasClass(item, "pdf-color-000000-ff"));
        });
        Assert.Contains(".pdf-font-times-roman{font-family:'Times-Roman', serif}", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-font-size-10{font-size:10pt}", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-color-000000-ff{color:#000000}", html.Css, StringComparison.Ordinal);
        Assert.DoesNotContain("[3]", items[0].Value, StringComparison.Ordinal);
        Assert.Contains("continued on the next source page", items[0].Value, StringComparison.Ordinal);
        Assert.Single(items[0].Descendants(), element =>
            HasClass(element, "pdf-semantic-page-break") &&
            element.Attribute("data-page-number")?.Value == "3");
        Assert.Contains(items[0].Descendants("a"), link =>
            link.Attribute("href")?.Value == "https://doi.org/10.1000/first");
        XElement citedTitle = Assert.Single(items[0].Descendants("cite"));
        Assert.Equal("Analytical Engines", citedTitle.Value);
        Assert.Contains(citedTitle.DescendantsAndSelf(), element => HasClass(element, "pdf-semantic-italic"));
        XElement person = Assert.Single(items[1].Descendants("em"), element => element.Value == "Noether, E.");
        Assert.True(HasClass(person, "pdf-semantic-italic"));
        Assert.Empty(items[1].Descendants("cite"));

        XElement inTextCitation = Assert.Single(ElementsByClass(dom, "pdf-semantic-link"), link =>
            link.Value.Contains("[3]", StringComparison.Ordinal));
        Assert.Equal("#cite.Lovelace2020", inTextCitation.Attribute("href")?.Value);
        Assert.NotNull(dom.Descendants().SingleOrDefault(element =>
            element.Attribute("id")?.Value == inTextCitation.Attribute("href")?.Value.TrimStart('#')));
        Assert.Single(dom.Descendants("ol"), element => HasClass(element, "pdf-semantic-bibliography"));
    }

    [Fact]
    public void Convert_SemanticTextMode_EmitsOnlyEvidenceBackedInlineSemantics()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(CreateInlineSemanticLayoutFixture(), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement published = Assert.Single(dom.Descendants("time"), element => element.Value == "March 14, 2024");
        Assert.Equal("2024-03-14", published.Attribute("datetime")?.Value);
        XElement timeline = Assert.Single(dom.Descendants("time"), element => element.Value == "2024-04-05");
        Assert.Equal("2024-04-05", timeline.Attribute("datetime")?.Value);
        Assert.DoesNotContain(dom.Descendants("time"), element => element.Value.Contains("03/04/2024", StringComparison.Ordinal));

        XElement abbreviation = Assert.Single(dom.Descendants("abbr"));
        Assert.Equal("WHO", abbreviation.Value);
        Assert.Equal("World Health Organization", abbreviation.Attribute("title")?.Value);
        Assert.DoesNotContain(dom.Descendants("abbr"), element => element.Value == "NASA");

        string[] smallText = dom.Descendants("small").Select(static element => element.Value).ToArray();
        Assert.Contains(smallText, static text => text.StartsWith("Published:", StringComparison.Ordinal));
        Assert.Contains(smallText, static text => text.StartsWith("Updated:", StringComparison.Ordinal));
        Assert.Contains(smallText, static text => text.StartsWith("Copyright", StringComparison.Ordinal));
        Assert.DoesNotContain(smallText, static text => text.Contains("Ordinary smaller", StringComparison.Ordinal));

        XElement captionTitle = Assert.Single(dom.Descendants("cite"), element =>
            element.Value == "The Design of Everyday Things");
        Assert.Contains(captionTitle.DescendantsAndSelf(), element => HasClass(element, "pdf-semantic-italic"));
        XElement emphasis = Assert.Single(dom.Descendants("em"), element => element.Value == "important emphasis");
        Assert.True(HasClass(emphasis, "pdf-semantic-italic"));
        Assert.DoesNotContain(dom.Descendants("cite"), element => element.Value == "important emphasis");

        string visibleText = dom.Root?.Value ?? string.Empty;
        Assert.Contains("World Health Organization (WHO) issued guidance.", visibleText, StringComparison.Ordinal);
        Assert.Contains("Updated: 03/04/2024", visibleText, StringComparison.Ordinal);
        Assert.Contains("Copyright 2026 Example. All rights reserved.", visibleText, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-small", html.Css, StringComparison.Ordinal);
        Assert.Contains("font-size: inherit", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_FormDateLabels_EmitInvariantTimeWithoutGuessingNumericDates()
    {
        PdfLayoutFormControl[] controls =
        [
            new PdfLayoutFormControl(
                0,
                "published",
                "Published",
                PdfLayoutFormControlKind.Text,
                new PdfLayoutRectangle(180f, 120f, 180f, 20f),
                sourceLabelText: "Published: 14 March 2024"),
            new PdfLayoutFormControl(
                1,
                "updated",
                "Updated",
                PdfLayoutFormControlKind.Text,
                new PdfLayoutRectangle(180f, 160f, 180f, 20f),
                sourceLabelText: "Updated: 03/04/2024")
        ];
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            pageNumber: 1,
            mediaBox: pageBounds,
            cropBox: pageBounds,
            width: pageBounds.Width,
            height: pageBounds.Height,
            rotation: 0,
            glyphs: [],
            runs: [],
            lines: [],
            blocks: [],
            images: [],
            paths: [],
            shadings: [],
            vectorGroups: [],
            links: [],
            diagnostics: [],
            formControls: controls);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        }).Html);

        XElement time = Assert.Single(dom.Descendants("time"));
        Assert.Equal("14 March 2024", time.Value);
        Assert.Equal("2024-03-14", time.Attribute("datetime")?.Value);
        XElement ambiguous = Assert.Single(dom.Descendants("label"), element =>
            element.Value == "Updated: 03/04/2024");
        Assert.Empty(ambiguous.Descendants("time"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_ArxivReferencesRemainOneLinkedBibliography()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement bibliography = Assert.Single(ElementsByClass(dom, "pdf-semantic-bibliography"));
        XElement[] items = bibliography.Elements("li").ToArray();
        Assert.Equal(40, items.Length);
        Assert.DoesNotContain(items, item => item.Value.TrimStart().StartsWith("[", StringComparison.Ordinal));
        Assert.All(items, item =>
        {
            string[] classes = item.Attribute("class")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
            Assert.Single(classes, className =>
                className.StartsWith("pdf-font-nimbusromno9l-", StringComparison.Ordinal));
            Assert.Single(classes, className =>
                className.StartsWith("pdf-font-size-", StringComparison.Ordinal));
            Assert.True(HasClass(item, "pdf-color-000000-ff"));
        });
        Assert.Contains(items, item => HasClass(item, "pdf-font-size-9"));
        Assert.Contains(items, item => HasClass(item, "pdf-font-size-10"));

        XElement[] pageBreaks = bibliography.Descendants()
            .Where(element => HasClass(element, "pdf-semantic-page-break"))
            .ToArray();
        Assert.Equal(["11", "12"], pageBreaks.Select(element => element.Attribute("data-page-number")?.Value));
        Assert.All(pageBreaks, pageBreak => Assert.Single(pageBreak.Ancestors("li")));
        XElement pageElevenItem = Assert.Single(pageBreaks[0].Ancestors("li"));
        Assert.True(HasClass(pageElevenItem, "pdf-font-nimbusromno9l-regu"));
        Assert.True(HasClass(pageElevenItem, "pdf-font-size-9"));
        Assert.True(HasClass(pageElevenItem, "pdf-color-000000-ff"));

        HashSet<string> ids = dom.Descendants()
            .Select(element => element.Attribute("id")?.Value)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        string[] citationTargets = dom.Descendants("a")
            .Select(link => link.Attribute("href")?.Value)
            .OfType<string>()
            .Where(href => href.StartsWith("#cite.", StringComparison.Ordinal))
            .Select(static href => Uri.UnescapeDataString(href[1..]))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        Assert.NotEmpty(citationTargets);
        Assert.All(citationTargets, target => Assert.Contains(target, ids));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_ArxivReferencesPreserveSourceTypographyInBrowser()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludePaths = false
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync();
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        string[] typography = await page.EvaluateAsync<string[]>(
            """
            () => {
              const firstItem = document.querySelector('.pdf-semantic-bibliography > li');
              const crossPageItem = document.querySelector('#page-11').closest('li');
              const firstStyle = getComputedStyle(firstItem);
              const firstMarkerStyle = getComputedStyle(firstItem, '::marker');
              const crossPageStyle = getComputedStyle(crossPageItem);
              const crossPageMarkerStyle = getComputedStyle(crossPageItem, '::marker');
              return [
                firstStyle.fontFamily,
                firstStyle.fontSize,
                firstStyle.color,
                firstMarkerStyle.fontFamily,
                firstMarkerStyle.fontSize,
                firstMarkerStyle.color,
                crossPageStyle.fontFamily,
                crossPageStyle.fontSize,
                crossPageStyle.color,
                crossPageMarkerStyle.fontFamily,
                crossPageMarkerStyle.fontSize,
                crossPageMarkerStyle.color
              ];
            }
            """);

        Assert.Contains("NimbusRomNo9L-Regu", typography[0], StringComparison.Ordinal);
        Assert.Equal("12px", typography[1]);
        Assert.Equal("rgb(0, 0, 0)", typography[2]);
        Assert.Contains("NimbusRomNo9L-Regu", typography[3], StringComparison.Ordinal);
        Assert.Equal("12px", typography[4]);
        Assert.Equal("rgb(0, 0, 0)", typography[5]);
        Assert.Contains("NimbusRomNo9L-Regu", typography[6], StringComparison.Ordinal);
        Assert.Equal("12px", typography[7]);
        Assert.Equal("rgb(0, 0, 0)", typography[8]);
        Assert.Contains("NimbusRomNo9L-Regu", typography[9], StringComparison.Ordinal);
        Assert.Equal("12px", typography[10]);
        Assert.Equal("rgb(0, 0, 0)", typography[11]);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsBulletLinesAsListItems()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (\225 First member) Tj
            0 -18 Td (\225 Second member) Tj
            0 -18 Td (\225 Third member) Tj
            0 -18 Td (\225 Fourth member) Tj
            0 -18 Td (\225 Fifth member) Tj
            0 -18 Td (\225 Sixth member) Tj
            0 -18 Td (\225 Seventh member) Tj
            0 -18 Td (\225 Eighth member) Tj
            0 -18 Td (\225 Ninth member) Tj
            ET
            """);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement list = Assert.Single(dom.Descendants("ul"));
        Assert.Equal(new[]
            {
                "First member", "Second member", "Third member", "Fourth member", "Fifth member",
                "Sixth member", "Seventh member", "Eighth member", "Ninth member"
            },
            list.Elements("li").Select(item => item.Value.Trim()).ToArray());
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsLabelledNestedDocumentNavigationWithCssLeaders()
    {
        PdfLayoutDocument layout = CreateDocumentIndexLayoutFixture(includeImages: false);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement navigation = Assert.Single(dom.Descendants("nav"), element =>
            HasClass(element, "pdf-semantic-document-index"));
        XElement heading = Assert.Single(navigation.Elements(), element =>
            element.Name.LocalName.StartsWith("h", StringComparison.Ordinal));
        Assert.Equal("Table of Contents", heading.Value);
        Assert.Equal(heading.Attribute("id")?.Value, navigation.Attribute("aria-labelledby")?.Value);

        XElement rootList = Assert.Single(navigation.Elements("ol"));
        XElement[] rootItems = rootList.Elements("li").ToArray();
        Assert.Equal(2, rootItems.Length);
        Assert.Single(rootItems[0].Elements("ol"));
        Assert.Single(rootItems[1].Elements("ol"));
        XElement[] pageNumbers = ElementsByClass(dom, "pdf-semantic-document-index-page-number").ToArray();
        Assert.Equal(["1", "2", "A-1", "A-2"], pageNumbers.Select(static element => element.Value));
        Assert.All(ElementsByClass(dom, "pdf-semantic-document-index-leader"), leader =>
        {
            Assert.Empty(leader.Value);
            Assert.Equal("true", leader.Attribute("aria-hidden")?.Value);
        });
        Assert.DoesNotContain("...", navigation.Value, StringComparison.Ordinal);

        XElement firstEntry = Assert.Single(ElementsByClass(dom, "pdf-semantic-document-index-entry"), entry =>
            entry.Value.Contains("1. Introduction", StringComparison.Ordinal));
        Assert.Equal("#page-2", firstEntry.Attribute("href")?.Value);
        Assert.Contains(dom.Descendants(), element => element.Attribute("id")?.Value == "page-2");
        Assert.All(ElementsByClass(dom, "pdf-semantic-document-index-entry"), entry =>
            Assert.Null(entry.Attribute("style")));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));

        Assert.Contains(
            "grid-template-columns: auto minmax(1em, 1fr) auto;",
            html.Css,
            StringComparison.Ordinal);
        Assert.Contains("border-bottom: 0.08em dotted currentColor;", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesImageBackedIndexRowsWithSemanticNavigationIsland()
    {
        PdfLayoutDocument layout = CreateDocumentIndexLayoutFixture(includeImages: true);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement fallbackPage = Assert.Single(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.Equal("1", fallbackPage.Attribute("data-page-number")?.Value);
        XElement navigation = Assert.Single(dom.Descendants("nav"), element =>
            HasClass(element, "pdf-semantic-document-index"));
        Assert.True(HasClass(navigation, "pdf-semantic-document-index-island"));
        Assert.Equal(
            layout.Pages[0].Images.Select(static image => image.AssetId),
            fallbackPage.Descendants("img").Select(image => image.Attribute("data-asset-id")?.Value));
        Assert.Equal(42, fallbackPage.Descendants("img").Count());
        Assert.Equal(
            25,
            fallbackPage.Descendants("a").Count(element => HasClass(element, "pdf-link-overlay")));
        Assert.Contains("clip-path: inset(50%);", html.Css, StringComparison.Ordinal);
        Assert.Contains("position: absolute;", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_UnrelatedIndexPageGraphicDoesNotTriggerFixedFallback()
    {
        PdfLayoutDocument layout = CreateDocumentIndexLayoutFixture(
            includeImages: false,
            includeUnrelatedImage: true);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Single(layout.Pages[0].Images);
        XElement navigation = Assert.Single(dom.Descendants("nav"), element =>
            HasClass(element, "pdf-semantic-document-index"));
        Assert.False(HasClass(navigation, "pdf-semantic-document-index-island"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsWrappedBulletItemsAndPreservesInlineFormatting()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            1 0 0 1 72 748 Tm
            (Context line one keeps semantic flow active.) Tj
            1 0 0 1 72 736 Tm
            (Context line two establishes ordinary prose.) Tj
            1 0 0 1 72 724 Tm
            (Context line three completes the opening paragraph.) Tj
            1 0 0 1 72 700 Tm
            (The following perspectives apply:) Tj
            1 0 0 1 72 684 Tm
            (\225 ) Tj /F2 12 Tf (Federal perspective) Tj /F1 12 Tf (: first wrapped item) Tj
            1 0 0 1 90 672 Tm
            (continues on an indented visual line.) Tj
            1 0 0 1 72 656 Tm
            (\225 ) Tj /F2 12 Tf (Nonfederal perspective) Tj /F1 12 Tf (: second wrapped item) Tj
            1 0 0 1 90 644 Tm
            (also preserves its continuation text.) Tj
            1 0 0 1 72 620 Tm
            (Ordinary prose resumes after the list.) Tj
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement semanticListElement = Assert.Single(semanticPage.Elements, static element =>
            element.Kind == PdfSemanticElementKind.List);
        PdfSemanticList semanticList = Assert.IsType<PdfSemanticList>(semanticListElement.SemanticList);
        Assert.Equal(2, semanticList.Items.Count);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement list = Assert.Single(dom.Descendants("ul"));
        XElement[] items = list.Elements("li").ToArray();
        Assert.Equal(2, items.Length);
        Assert.Contains("first wrapped item continues on an indented visual line", items[0].Value, StringComparison.Ordinal);
        Assert.Contains("second wrapped item also preserves its continuation text", items[1].Value, StringComparison.Ordinal);
        Assert.Contains(items[0].Descendants(), element =>
            HasClass(element, "pdf-semantic-italic") &&
            element.Value == "Federal perspective");
        Assert.Contains(dom.Descendants("p"), paragraph =>
            paragraph.Value == "Ordinary prose resumes after the list.");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsNativeDefinitionListWithSourceColumnWidth()
    {
        PdfLayoutDocument layout = CreateDefinitionListLayoutFixture(columns: true);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement list = Assert.Single(dom.Descendants("dl"));
        Assert.Equal(new[] { "API", "CUI", "MFA", "SIEM" },
            list.Elements("dt").Select(static term => term.Value.Trim()).ToArray());
        Assert.Equal(4, list.Elements("dd").Count());
        Assert.Contains("Controlled Unclassified Information", list.Elements("dd").ElementAt(1).Value, StringComparison.Ordinal);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-columns"));
        Assert.Empty(dom.Descendants("table"));

        Dictionary<string, string> style = ParseStyle(list.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePoints(style["--pdf-semantic-term-width"]), 55f, 65f);
        Assert.InRange(ParsePoints(style["--pdf-semantic-definition-gap"]), 70f, 90f);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsNativeBlockQuoteWithSourceAttribution()
    {
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Ordinary body prose establishes the surrounding document rhythm.", 72f, 50f, 440f),
            CreateScientificFixtureLine("“The Ghent PDF Output Suite 5.0 was created to check whether a PDF output", 72f, 120f, 450f),
            CreateScientificFixtureLine("workflow conforms to PDF/X-4 and can process production files reliably", 72f, 133f, 430f),
            CreateScientificFixtureLine("without unexpected problems worldwide”, stated Ada Lovelace, workflow chair.", 72f, 146f, 455f),
            CreateScientificFixtureLine("Ordinary body prose resumes after the attributed quotation.", 72f, 194f, 390f)
        ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement blockquote = Assert.Single(dom.Descendants("blockquote"));
        Assert.True(HasClass(blockquote, "pdf-semantic-blockquote"));
        XElement quoteText = Assert.Single(blockquote.Elements("p"));
        Assert.StartsWith("“The Ghent PDF Output Suite", quoteText.Value);
        Assert.EndsWith("worldwide”,", quoteText.Value, StringComparison.Ordinal);
        Assert.Equal(
            "stated Ada Lovelace, workflow chair.",
            Assert.Single(blockquote.Elements("footer")).Value);
        Assert.DoesNotMatch(
            @"\.pdf-semantic-(?:blockquote|aside)\s*\{[^}]*position\s*:\s*absolute",
            converted.Css);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_FixedFallbackRetainsSourceSizedBlockQuoteIsland()
    {
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Ordinary body prose establishes the surrounding document rhythm.", 72f, 72f, 440f),
            CreateScientificFixtureLine("“The Ghent PDF Output Suite 5.0 was created to check whether a PDF output", 72f, 120f, 450f),
            CreateScientificFixtureLine("workflow conforms to PDF/X-4 and can process production files reliably", 72f, 133f, 430f),
            CreateScientificFixtureLine("without unexpected problems worldwide”, stated Ada Lovelace, workflow chair.", 72f, 146f, 455f),
            CreateScientificFixtureLine("Ordinary body prose resumes after the attributed quotation.", 72f, 194f, 390f)
        ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement fallbackPage = Assert.Single(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.True(HasClass(fallbackPage, "pdf-semantic-layout-fallback-page-with-islands"));
        XElement blockquote = Assert.Single(fallbackPage.Elements("blockquote"));
        Assert.True(HasClass(blockquote, "pdf-semantic-fallback-island"));
        Assert.True(
            HasClass(blockquote, "pdf-font-times-roman"),
            blockquote.Attribute("class")?.Value);
        Assert.True(HasClass(blockquote, "pdf-font-size-10"));
        Assert.EndsWith(
            "worldwide”,",
            Assert.Single(blockquote.Elements("p")).Value,
            StringComparison.Ordinal);
        Assert.Equal("stated Ada Lovelace, workflow chair.", Assert.Single(blockquote.Elements("footer")).Value);

        Dictionary<string, string> style = ParseStyle(blockquote.Attribute("style")?.Value ?? "");
        Assert.Equal(72f, ParsePoints(style["--pdf-semantic-island-left"]), 2);
        Assert.Equal(120f, ParsePoints(style["--pdf-semantic-island-top"]), 2);
        Assert.Equal(455f, ParsePoints(style["--pdf-semantic-island-width"]), 2);
        Assert.Equal(13f, ParsePoints(style["--pdf-semantic-island-line-height"]), 2);
        Assert.DoesNotContain("position", blockquote.Attribute("style")?.Value ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fallbackPage.Elements("span"), element =>
            HasClass(element, "pdf-text-run") &&
            element.Value.Contains("Ghent PDF Output", StringComparison.Ordinal));
        Assert.Contains(fallbackPage.Elements("span"), element =>
            HasClass(element, "pdf-text-run") &&
            (element.Attribute("style")?.Value.Contains("position:absolute", StringComparison.Ordinal) ?? false));
        Assert.DoesNotMatch(
            @"\.pdf-semantic-blockquote\.pdf-semantic-fallback-island\s*\{[^}]*position\s*:\s*absolute",
            converted.Css);
        Assert.Matches(
            @"\.pdf-semantic-blockquote\.pdf-semantic-fallback-island\s*\{[^}]*margin\s*:\s*var\(--pdf-semantic-island-top\)",
            converted.Css);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_BlockQuoteWithoutAttributionHasNoFooter()
    {
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Ordinary body prose establishes the full measure used by nearby paragraphs.", 72f, 50f, 460f),
            CreateScientificFixtureLine("A second body line confirms the normal left and right margins.", 72f, 85f, 430f),
            CreateScientificFixtureLine("This deliberately inset passage carries a sustained observation about reliable", 108f, 132f, 380f),
            CreateScientificFixtureLine("document exchange across several visual lines and remains independent from the", 108f, 145f, 380f),
            CreateScientificFixtureLine("surrounding narrative even without explicit quotation punctuation in the source.", 108f, 158f, 365f),
            CreateScientificFixtureLine("Ordinary body prose resumes at the established page margin after the passage.", 72f, 206f, 450f)
        ]);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement blockquote = Assert.Single(dom.Descendants("blockquote"));
        Assert.Empty(blockquote.Elements("footer"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_OrdinaryQuotedTextRemainsParagraphs()
    {
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Ordinary body prose establishes the surrounding document rhythm.", 72f, 50f, 440f),
            CreateScientificFixtureLine("The report calls this “a useful phrase” while continuing an ordinary", 72f, 120f, 430f),
            CreateScientificFixtureLine("paragraph whose quoted words are not a separate passage.", 72f, 133f, 360f),
            CreateScientificFixtureLine("“Quoted words” can also begin a normal paragraph that continues with", 72f, 180f, 430f),
            CreateScientificFixtureLine("the author’s own analysis over another visual line.", 72f, 193f, 330f)
        ]);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        Assert.Empty(dom.Descendants("blockquote"));
        Assert.Contains(dom.Descendants("p"), static paragraph =>
            paragraph.Value.StartsWith("The report calls this", StringComparison.Ordinal));
        Assert.Contains(dom.Descendants("p"), static paragraph =>
            paragraph.Value.StartsWith("“Quoted words”", StringComparison.Ordinal));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsLabelledFlowAsideForShadedCallout()
    {
        PdfLayoutPath shading = CreateSemanticCalloutPath(new PdfLayoutRectangle(96f, 116f, 400f, 88f));
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Ordinary body prose establishes the surrounding document rhythm.", 72f, 50f, 440f),
            CreateScientificFixtureLine("NOTE", 108f, 128f, 42f, 11f, "Times-Bold"),
            CreateScientificFixtureLine("This independent callout records a tangential implementation detail", 108f, 151f, 360f),
            CreateScientificFixtureLine("without interrupting the natural reading order of the main discussion.", 108f, 164f, 350f),
            CreateScientificFixtureLine("Ordinary body prose resumes outside the shaded callout.", 72f, 230f, 360f)
        ],
        [shading]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement aside = Assert.Single(dom.Descendants("aside"));
        Assert.Equal("NOTE", aside.Attribute("aria-label")?.Value);
        Assert.Equal("NOTE", Assert.Single(aside.Elements("header")).Value);
        Assert.Contains("tangential implementation detail", Assert.Single(aside.Elements("p")).Value, StringComparison.Ordinal);
        Assert.DoesNotContain("position:absolute", aside.Attribute("style")?.Value ?? "", StringComparison.Ordinal);
        Assert.True(HasClass(aside, "pdf-semantic-aside-source-decorated"));
        Dictionary<string, string> style = ParseStyle(aside.Attribute("style")?.Value ?? "");
        Assert.Equal(-12f, ParsePoints(style["--pdf-semantic-aside-inset-left"]), 2);
        Assert.Equal(400f, ParsePoints(style["--pdf-semantic-aside-source-width"]), 2);
        Assert.Equal("rgba(235,240,245,1)", style["--pdf-semantic-aside-source-background"]);
        Assert.Equal("rgba(51,102,153,1)", style["--pdf-semantic-aside-source-border-color"]);
        Assert.Equal(1.5f, ParsePoints(style["--pdf-semantic-aside-source-border-width"]), 2);
        Assert.Equal(12f, ParsePoints(style["--pdf-semantic-aside-source-padding-top"]), 2);
        Assert.Equal(28f, ParsePoints(style["--pdf-semantic-aside-source-padding-right"]), 2);
        Assert.Equal(32.5f, ParsePoints(style["--pdf-semantic-aside-source-padding-bottom"]), 2);
        Assert.Equal(12f, ParsePoints(style["--pdf-semantic-aside-source-padding-left"]), 2);
        Assert.Matches(
            @"\.pdf-semantic-aside-source-decorated\s*\{[^}]*box-sizing\s*:\s*border-box",
            converted.Css);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-vector-layer"));
        Assert.DoesNotMatch(
            @"\.pdf-semantic-aside\s*\{[^}]*position\s*:\s*absolute",
            converted.Css);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KnownInsetAsidePreservesNeutralSourceGeometry()
    {
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Ordinary body prose establishes the surrounding document rhythm.", 72f, 50f, 440f),
            CreateScientificFixtureLine("DISCUSSION", 126f, 108f, 72f, 10f, "Times-Bold"),
            CreateScientificFixtureLine("This labelled discussion remains tangential to the primary requirement and", 126f, 130f, 416f),
            CreateScientificFixtureLine("retains the narrower source measure without invented visual decoration.", 126f, 143f, 390f),
            CreateScientificFixtureLine("Ordinary body prose resumes at the established page margin.", 72f, 194f, 390f)
        ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement aside = Assert.Single(dom.Descendants("aside"));
        Assert.True(HasClass(aside, "pdf-semantic-aside-source-geometry"));
        Assert.False(HasClass(aside, "pdf-semantic-aside-source-decorated"));
        Dictionary<string, string> style = ParseStyle(aside.Attribute("style")?.Value ?? "");
        Assert.Equal(18f, ParsePoints(style["--pdf-semantic-aside-inset-left"]), 2);
        Assert.Equal(416f, ParsePoints(style["--pdf-semantic-aside-source-width"]), 2);
        Assert.DoesNotContain("source-background", aside.Attribute("style")?.Value ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("source-border", aside.Attribute("style")?.Value ?? "", StringComparison.Ordinal);
        Match asideRule = Assert.IsType<Match>(Regex.Match(
            converted.Css,
            @"\.pdf-semantic-aside\s*\{(?<body>[^}]*)\}"));
        Assert.True(asideRule.Success);
        string asideRuleBody = asideRule.Groups["body"].Value;
        Assert.DoesNotContain("border", asideRuleBody, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"padding\s*:\s*0\s*;", asideRuleBody);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsInlinePairsAsNativeDefinitionTerms()
    {
        PdfLayoutDocument layout = CreateDefinitionListLayoutFixture(columns: false);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement list = Assert.Single(dom.Descendants("dl"));
        Assert.Equal(4, list.Elements("dt").Count());
        Assert.Equal(4, list.Elements("dd").Count());
        Assert.Contains("Application programming interface", list.Elements("dd").First().Value, StringComparison.Ordinal);
        Assert.DoesNotContain(dom.Descendants("h2"), static heading => heading.Value == "API");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsMultipleTermsOnlyForSharedSourceDefinition()
    {
        PdfLayoutDocument layout = CreateDefinitionListAliasLayoutFixture();

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement list = Assert.Single(dom.Descendants("dl"));
        Assert.Equal(5, list.Elements("dt").Count());
        Assert.Equal(4, list.Elements("dd").Count());
        Assert.Equal(new[] { "API", "application interface" }, list.Elements("dt").Take(2)
            .Select(static term => term.Value.Trim())
            .ToArray());
        XElement sharedDefinition = list.Elements("dd").First();
        Assert.Contains("Application programming interfaces provide access", sharedDefinition.Value, StringComparison.Ordinal);
        Assert.Equal("1 / span 2", ParseStyle(sharedDefinition.Attribute("style")?.Value ?? "")["grid-row"]);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsPageMarkerInsideContinuingDefinition()
    {
        PdfLayoutDocument layout = CreateCrossPageDefinitionListLayoutFixture();

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement list = Assert.Single(dom.Descendants("dl"));
        XElement term = Assert.Single(list.Elements("dt"), static term => term.Value == "common secure configuration");
        XElement definition = term.ElementsAfterSelf("dd").First();
        XElement pageBreak = Assert.Single(definition.Descendants(), static element =>
            HasClass(element, "pdf-semantic-page-break"));
        Assert.Equal("page-2", pageBreak.Attribute("id")?.Value);
        Assert.Contains("operational requirements and implementation guidance", definition.Value, StringComparison.Ordinal);
        Assert.True(
            definition.Value.IndexOf("Recognized benchmarks", StringComparison.Ordinal) <
            definition.Value.IndexOf("operational requirements", StringComparison.Ordinal));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsDefinitionListOpenBetweenCompletedPageEntries()
    {
        PdfLayoutDocument layout = CreateCrossPageDefinitionListLayoutFixture(definitionContinues: false);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement list = Assert.Single(dom.Descendants("dl"));
        Assert.Equal(8, list.Elements("dt").Count());
        XElement completedDefinition = list.Elements("dd").ElementAt(3);
        Assert.Contains("Recognized benchmarks for systems.", completedDefinition.Value, StringComparison.Ordinal);
        Assert.Single(completedDefinition.Descendants(), static element =>
            HasClass(element, "pdf-semantic-page-break"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_ArxivApplicationBulletsRemainOneCompleteList()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludeLinks = false,
            IncludePaths = false
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement list = Assert.Single(dom.Descendants("ul"), list =>
            list.Elements("li").Any(item =>
                item.Value.Contains("encoder-decoder attention", StringComparison.Ordinal)));
        XElement[] items = list.Elements("li").ToArray();
        Assert.Equal(3, items.Length);
        Assert.Contains("[38, 2, 9]", items[0].Value, StringComparison.Ordinal);
        Assert.Contains("previous layer of the encoder", items[1].Value, StringComparison.Ordinal);
        Assert.Contains("illegal connections. See Figure 2.", items[2].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsOrderedAndNestedListsWithSourceNumbering()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            1 0 0 1 72 748 Tm (Opening body line establishes normal prose.) Tj
            1 0 0 1 72 736 Tm (A second line establishes vertical rhythm.) Tj
            1 0 0 1 72 700 Tm (3. First parent) Tj
            1 0 0 1 96 684 Tm (a. First child) Tj
            1 0 0 1 96 668 Tm (b. Second child) Tj
            1 0 0 1 72 652 Tm (4. Second parent) Tj
            1 0 0 1 72 636 Tm (6. Fourth source value) Tj
            ET
            """);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document), new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement root = dom.Descendants("ol").First(list => list.Parent?.Name.LocalName != "li");
        Assert.Equal("3", root.Attribute("start")?.Value);
        XElement[] rootItems = root.Elements("li").ToArray();
        Assert.Equal(3, rootItems.Length);
        Assert.Null(rootItems[0].Attribute("value"));
        Assert.Null(rootItems[1].Attribute("value"));
        Assert.Equal("6", rootItems[2].Attribute("value")?.Value);

        XElement nested = Assert.Single(rootItems[0].Elements("ol"));
        Assert.Equal("a", nested.Attribute("type")?.Value);
        Assert.Equal(["First child", "Second child"], nested.Elements("li").Select(static item => item.Value.Trim()));
    }

    [Fact]
    public void Convert_SemanticTextMode_ListItemsPreserveRichInlineContent()
    {
        PdfLayoutDocument layout = CreateRichListLayoutFixture();
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        Assert.True(
            semanticPage.Elements.Count(static element => element.Kind == PdfSemanticElementKind.List) == 1,
            string.Join(Environment.NewLine, semanticPage.Elements.Select(element =>
                $"{element.Kind} ({element.Lines.Count} lines): {element.Text}")));
        Assert.Contains(semanticPage.Elements, static element => element.Kind == PdfSemanticElementKind.Footnote);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        XDocument dom = ParseHtml(html.Html);

        XElement firstItem = Assert.Single(dom.Descendants("ul")).Elements("li").First();
        Assert.Contains(firstItem.Descendants(), element =>
            HasClass(element, "pdf-semantic-bold") && element.Value == "Bold");
        Assert.Contains(firstItem.Descendants(), element =>
            HasClass(element, "pdf-semantic-italic") && element.Value == "italic");
        Assert.Contains(firstItem.Descendants("em"), element => element.Value == "italic");
        Assert.Empty(firstItem.Descendants("cite"));
        Assert.Empty(firstItem.Descendants("small"));
        Assert.Contains(firstItem.Descendants("sub"), element => element.Value == "2");
        Assert.Contains(firstItem.Descendants("sup"), element => element.Value == "3");
        Assert.Contains(firstItem.Descendants("a"), element =>
            element.Attribute("href")?.Value == "https://example.com/list");
        Assert.True(
            firstItem.Descendants("a").Any(element =>
                HasClass(element, "pdf-semantic-footnote-ref") && element.Value == "*"),
            firstItem.ToString(SaveOptions.DisableFormatting));
        Assert.All(
            ElementsByClass(dom, "pdf-semantic-footnote"),
            static footnote => Assert.Empty(footnote.Descendants("small")));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_RendersDetectedGridWithSourceGeometry()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("4PP-Highlighting.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1400
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        GridRenderMetrics metrics = await page.EvaluateAsync<GridRenderMetrics>(
            """
            () => {
              const grid = document.querySelector(".pdf-semantic-line-grid");
              const rows = Array.from(grid.querySelectorAll(".pdf-semantic-line-grid-row"));
              const firstRow = rows[0].getBoundingClientRect();
              const secondRow = rows[1].getBoundingClientRect();
              const firstCells = Array.from(rows[0].querySelectorAll(".pdf-semantic-line-grid-cell"));
              const firstCell = firstCells[0].getBoundingClientRect();
              const secondCell = firstCells[1].getBoundingClientRect();
              const gridBox = grid.getBoundingClientRect();
              const firstHighlight = grid.querySelector("mark.pdf-semantic-mark").getBoundingClientRect();
              return {
                rowCount: rows.length,
                highlightCount: grid.querySelectorAll("mark.pdf-semantic-mark").length,
                firstCellLeft: firstCell.left - gridBox.left,
                secondCellLeft: secondCell.left - gridBox.left,
                firstCellTop: firstCell.top - gridBox.top,
                firstRowStep: secondRow.top - firstRow.top,
                firstHighlightWidth: firstHighlight.width
              };
            }
            """);

        const float cssPixelsPerPoint = 96f / 72f;
        Assert.Equal(84, metrics.RowCount);
        Assert.Equal(16, metrics.HighlightCount);
        AssertWithin(1f, 36f * cssPixelsPerPoint, (float)metrics.FirstCellLeft);
        AssertWithin(1f, 306f * cssPixelsPerPoint, (float)metrics.SecondCellLeft);
        AssertWithin(1f, 44.579f * cssPixelsPerPoint, (float)metrics.FirstCellTop);
        AssertWithin(1f, (52.679f - 44.579f) * cssPixelsPerPoint, (float)metrics.FirstRowStep);
        AssertWithin(1f, layout.Pages[0].TextHighlights[0].Bounds.Width * cssPixelsPerPoint, (float)metrics.FirstHighlightWidth);
    }

    [Fact]
    public void Convert_SemanticTextUsesMarkForOnlyTheCoveredPartOfALine()
    {
        using PDDocument document = CreateTextDocument("""
            1 0.5 0 rg
            102 698.5 33.4 8 re
            f
            0 0 0 rg
            BT /F1 10 Tf 72 700 Td (left 01 marked tail) Tj ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement mark = Assert.Single(dom.Descendants("mark"));
        Assert.Equal("marked", mark.Value);
        Assert.Contains("left 01 ", mark.Parent?.Value, StringComparison.Ordinal);
        Assert.Contains(" tail", mark.Parent?.Value, StringComparison.Ordinal);
        Dictionary<string, string> style = ParseStyle(mark.Attribute("style")?.Value ?? "");
        Assert.Equal("rgba(255,128,0,1)", style["--pdf-semantic-mark-background"]);
        AssertWithin(0.01f, 33.4f, ParsePoints(style["--pdf-semantic-mark-width"]));
    }

    [Fact]
    public void Convert_SemanticTableFillRemainsPresentational()
    {
        using PDDocument document = CreateFilledTableDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        Assert.Single(layout.Pages[0].TextHighlights);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        Assert.NotEmpty(dom.Descendants("table"));
        Assert.Empty(dom.Descendants("mark"));
    }


    [Fact]
    public void Convert_EmitsPageContainersMatchingLayoutDimensions()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (Hello HTML) Tj
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);

        XElement page = Assert.Single(ElementsByClass(dom, "pdf-page"));
        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        Assert.Equal("1", page.Attribute("data-page-number")?.Value);
        Dictionary<string, string> style = ParseStyle(page.Attribute("style")?.Value ?? "");
        AssertClose(layoutPage.Width, ParsePoints(style["width"]));
        AssertClose(layoutPage.Height, ParsePoints(style["height"]));
    }

    [Fact]
    public void Convert_EmitsSelectablePositionedTextWithHighCoverage()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (First line) Tj
            0 -24 Td
            (Second line) Tj
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement[] spans = ElementsByClass(dom, "pdf-text-run").ToArray();

        Assert.Equal(layout.Pages[0].Runs.Count, spans.Length);
        Assert.True(TextCoverage(layout.Text, dom.Root?.Value ?? "") >= 0.99);
        Assert.All(spans, span =>
        {
            Dictionary<string, string> style = ParseStyle(span.Attribute("style")?.Value ?? "");
            Assert.Equal("absolute", style["position"]);
            Assert.True(ParsePoints(style["left"]) >= 0);
            Assert.True(ParsePoints(style["top"]) >= 0);
            Assert.True(ParsePoints(style["font-size"]) > 0);
        });
    }

    [Fact]
    public void Convert_SemanticTextMode_EmitsGroupedArxivElements()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludeLinks = false,
            IncludePaths = false
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-text-run"));
        Assert.Contains(".pdf-font-", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-color-", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-justified", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-measured-width", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-align-center", html.Css, StringComparison.Ordinal);

        XElement verticalHeader = Assert.Single(dom.Descendants("header"), header =>
            header.Value.Contains("arXiv:1706.03762v7", StringComparison.Ordinal));
        Assert.Contains("pdf-semantic-positioned", verticalHeader.Attribute("class")?.Value);
        Assert.Contains("pdf-semantic-vertical", verticalHeader.Attribute("class")?.Value);
        Dictionary<string, string> verticalStyle = ParseStyle(verticalHeader.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePoints(verticalStyle["top"]), 550f, 590f);

        XElement permissionHeader = Assert.Single(dom.Descendants("header"), header =>
            header.Value.Contains("Provided proper attribution", StringComparison.Ordinal));
        Assert.DoesNotContain("pdf-semantic-positioned", permissionHeader.Attribute("class")?.Value ?? "");
        Assert.Contains("reproduce the tables and figures in this paper solely for use in journalistic or", permissionHeader.Value, StringComparison.Ordinal);
        Assert.Contains("scholarly works.", permissionHeader.Value, StringComparison.Ordinal);

        XElement title = Assert.Single(dom.Descendants("h1"), element =>
            element.Value.Contains("Attention Is All You Need", StringComparison.Ordinal));
        Assert.Null(title.Attribute("data-semantic-kind"));
        Assert.Contains("pdf-semantic-title", title.Attribute("class")?.Value);
        Assert.DoesNotContain("pdf-semantic-title-rule-top", title.Attribute("class")?.Value ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("pdf-semantic-title-rule-bottom", title.Attribute("class")?.Value ?? "", StringComparison.Ordinal);
        Assert.Null(title.Attribute("style"));

        XElement[] authors = ElementsByClass(dom, "pdf-semantic-author-block").ToArray();
        Assert.Equal(8, authors.Length);
        Assert.All(authors, author => Assert.Equal("address", author.Name.LocalName));
        XElement[] authorRows = ElementsByClass(dom, "pdf-semantic-author-row").ToArray();
        Assert.Equal(new[] { 4, 3, 1 }, authorRows
            .Select(row => row.Descendants().Count(element => HasClass(element, "pdf-semantic-author-block")))
            .ToArray());
        Assert.Contains(authors, author =>
            author.Value.Contains("Ashish Vaswani", StringComparison.Ordinal) &&
            author.Value.Contains("avaswani@google.com", StringComparison.Ordinal));
        Assert.Contains(authors, author =>
            author.Value.Contains("Illia Polosukhin", StringComparison.Ordinal) &&
            author.Value.Contains("illia.polosukhin@gmail.com", StringComparison.Ordinal));
        XElement ashish = Assert.Single(authors, author => author.Value.Contains("Ashish Vaswani", StringComparison.Ordinal));
        XElement[] ashishLines = ashish.Descendants().Where(element => HasClass(element, "pdf-semantic-line")).ToArray();
        Assert.True(ashishLines.Length >= 3);
        Assert.NotEqual(ashishLines[0].Attribute("class")?.Value, ashishLines[^1].Attribute("class")?.Value);
        XElement[] asteriskReferences = dom.Descendants("a").Where(link =>
            link.Attribute("href")?.Value == "#page-1-fn-asterisk" &&
            link.Value == "∗").ToArray();
        Assert.Equal(8, asteriskReferences.Length);
        Assert.All(asteriskReferences, reference => Assert.Equal("sup", reference.Parent?.Name.LocalName));

        XElement abstractHeading = Assert.Single(dom.Descendants("h2"), element => element.Value == "Abstract");
        Assert.Null(abstractHeading.Attribute("data-semantic-kind"));
        Assert.Contains("pdf-semantic-align-center", abstractHeading.Attribute("class")?.Value);
        XElement abstractParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("The dominant sequence transduction models", StringComparison.Ordinal) &&
            paragraph.Value.Contains("large and limited training data.", StringComparison.Ordinal));
        Assert.Contains("pdf-semantic-justified", abstractParagraph.Attribute("class")?.Value);
        Assert.Contains("pdf-semantic-measured-width", abstractParagraph.Attribute("class")?.Value);
        Dictionary<string, string> abstractStyle = ParseStyle(abstractParagraph.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePercent(abstractStyle["--pdf-semantic-width"]), 80f, 84f);
        Assert.Equal("center", abstractStyle["--pdf-semantic-align-self"]);

        XElement introductionHeading = Assert.Single(dom.Descendants("h2"), heading => heading.Value == "1 Introduction");
        Assert.DoesNotContain("pdf-semantic-align-center", introductionHeading.Attribute("class")?.Value ?? "");
        XElement pageNumberFooter = Assert.Single(ElementsByClass(dom, "pdf-semantic-footer"), footer => footer.Value == "2");
        Assert.Contains("pdf-semantic-align-center", pageNumberFooter.Attribute("class")?.Value);
        XElement pageEndParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("Most competitive neural sequence transduction models", StringComparison.Ordinal));
        Assert.DoesNotContain("pdf-semantic-measured-width", pageEndParagraph.Attribute("class")?.Value ?? "");
        XElement[] footnotes = ElementsByClass(dom, "pdf-semantic-footnote").ToArray();
        Assert.True(footnotes.Length >= 4);
        Assert.All(footnotes, footnote => Assert.Equal("li", footnote.Name.LocalName));
        Assert.Equal(footnotes.Length, footnotes.Select(footnote => footnote.Attribute("id")?.Value).Distinct().Count());
        XElement asteriskFootnote = Assert.Single(footnotes, footnote =>
            footnote.Attribute("id")?.Value == "page-1-fn-asterisk");
        XElement numericFootnote = Assert.Single(footnotes, footnote =>
            footnote.Attribute("id")?.Value == "page-4-fn-4");
        XElement pageEightFootnote = Assert.Single(footnotes, footnote =>
            footnote.Attribute("id")?.Value == "page-8-fn-5");
        Assert.Null(asteriskFootnote.Attribute("value"));
        Assert.Equal("4", numericFootnote.Attribute("value")?.Value);
        Assert.Equal(
            asteriskReferences.Select(reference => "#" + reference.Parent!.Attribute("id")!.Value),
            asteriskFootnote.Descendants("a")
                .Where(link => HasClass(link, "pdf-semantic-footnote-backref"))
                .Select(link => link.Attribute("href")?.Value));
        AssertVisuallyHiddenAdditionalBacklinks(asteriskFootnote, 7);
        AssertVisuallyHiddenAdditionalBacklinks(pageEightFootnote, 1);
        XElement visibleMarker = Assert.Single(asteriskFootnote.Descendants(), element =>
            HasClass(element, "pdf-semantic-footnote-marker"));
        Assert.Single(visibleMarker.Elements("a"));

        const string additionalBacklinksSelector = ".pdf-semantic-footnote-backrefs {";
        int additionalBacklinksStart = html.Css.IndexOf(additionalBacklinksSelector, StringComparison.Ordinal);
        Assert.True(additionalBacklinksStart >= 0);
        int additionalBacklinksEnd = html.Css.IndexOf('}', additionalBacklinksStart);
        Assert.True(additionalBacklinksEnd > additionalBacklinksStart);
        string additionalBacklinksRule = html.Css[additionalBacklinksStart..additionalBacklinksEnd];
        Assert.Contains("clip: rect(0 0 0 0);", additionalBacklinksRule, StringComparison.Ordinal);
        Assert.Contains("clip-path: inset(50%);", additionalBacklinksRule, StringComparison.Ordinal);
        Assert.Contains("position: absolute;", additionalBacklinksRule, StringComparison.Ordinal);
        Assert.Contains("overflow: hidden;", additionalBacklinksRule, StringComparison.Ordinal);

        XElement[] footnoteSections = ElementsByClass(dom, "pdf-semantic-footnotes").ToArray();
        Assert.NotEmpty(footnoteSections);
        Assert.All(footnoteSections, section =>
        {
            Assert.Equal("section", section.Name.LocalName);
            Assert.Empty(section.Ancestors("aside"));
            Assert.Empty(section.Ancestors("p"));
            string labelId = Assert.IsType<XAttribute>(section.Attribute("aria-labelledby")).Value;
            XElement label = Assert.Single(section.Elements(), element => element.Attribute("id")?.Value == labelId);
            Assert.Equal("Footnotes", label.Value);
            XElement list = Assert.Single(section.Elements("ol"));
            Assert.Empty(list.Ancestors("p"));
            Assert.NotEmpty(list.Elements("li"));
            Assert.All(list.Elements("li"), item => Assert.True(HasClass(item, "pdf-semantic-footnote")));
        });
        Assert.Contains(ElementsByClass(dom, "pdf-semantic-footer"), footer =>
            footer.Value.Contains("31st Conference", StringComparison.Ordinal));
        Assert.Contains(".pdf-semantic-flow > footer.pdf-semantic-footer", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-footnotes::before", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_SemanticCode_UsesNativeWhitespaceAndBrowserSelectionText()
    {
        const string sourceCode = "LOAD  R0, [R1]\nSTORE R0, [R2]\n  ADD R0, #1";
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(CreateSemanticCodeFixtureLines());
        PdfSemanticElement semanticCode = Assert.Single(
            PdfSemanticExtractor.Extract(layout).Elements,
            static element => element.Kind == PdfSemanticElementKind.CodeBlock);
        Assert.Equal(sourceCode, semanticCode.Text);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement pre = Assert.Single(dom.Descendants("pre"), element =>
            HasClass(element, "pdf-semantic-code-block"));
        XElement blockCode = Assert.Single(pre.Elements("code"));
        Assert.Equal(sourceCode, blockCode.Value);
        Assert.Empty(pre.Descendants("span"));
        Assert.DoesNotContain(pre.DescendantsAndSelf(), element =>
            element.Attribute("style")?.Value.Contains("position:", StringComparison.Ordinal) == true);
        XElement inlineCode = Assert.Single(dom.Descendants("code"), element =>
            HasClass(element, "pdf-semantic-inline-code"));
        Assert.Equal("gpio_set()", inlineCode.Value);
        Assert.Contains(".pdf-semantic-code-block > code", html.Css, StringComparison.Ordinal);
        Assert.Contains("white-space: pre;", html.Css, StringComparison.Ordinal);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync();
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        string[] browserText = await browserPage.EvaluateAsync<string[]>(
            """
            () => {
              const pre = document.querySelector("pre.pdf-semantic-code-block");
              const code = pre.querySelector(":scope > code");
              const range = document.createRange();
              range.selectNodeContents(code);
              const selection = getSelection();
              selection.removeAllRanges();
              selection.addRange(range);
              const selectedText = selection.toString();
              selection.removeAllRanges();
              return [pre.textContent, code.textContent, selectedText];
            }
            """);

        Assert.Equal([sourceCode, sourceCode, sourceCode], browserText);
    }

    [Fact]
    public void Convert_AdamPageTwo_EmitsStructuredRuledAlgorithmWithRichRows()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("arxiv-adam-page-2.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        Assert.DoesNotContain('\f', html.Html);
        XDocument dom = ParseHtml(html.Html);

        XElement figure = Assert.Single(ElementsByClass(dom, "pdf-semantic-algorithm"));
        Assert.Equal("figure", figure.Name.LocalName);
        XElement caption = Assert.Single(figure.Elements("figcaption"));
        Assert.StartsWith("Algorithm 1: Adam", caption.Value, StringComparison.Ordinal);
        Assert.Contains("⊙", caption.Value, StringComparison.Ordinal);
        Assert.DoesNotContain('�', caption.Value);
        XElement rows = Assert.Single(figure.Elements("div"), element =>
            HasClass(element, "pdf-semantic-algorithm-rows"));
        Assert.Equal("list", rows.Attribute("role")?.Value);
        XElement[] sourceRows = rows.Elements("div")
            .Where(element => HasClass(element, "pdf-semantic-algorithm-row"))
            .ToArray();
        Assert.Equal(17, sourceRows.Length);
        Assert.Equal(4, sourceRows.Count(row => row.Value.StartsWith("Require:", StringComparison.Ordinal)));
        Assert.All(sourceRows, row =>
        {
            Assert.Equal("listitem", row.Attribute("role")?.Value);
            Assert.Single(row.Elements("code"));
        });
        Assert.StartsWith("while", sourceRows[7].Value, StringComparison.Ordinal);
        Assert.StartsWith("end while", sourceRows[^2].Value, StringComparison.Ordinal);
        Assert.StartsWith("return", sourceRows[^1].Value, StringComparison.Ordinal);
        Assert.Contains('←', sourceRows[8].Value);
        Assert.True(sourceRows[8].Value.IndexOf('←') > sourceRows[8].Value.IndexOf('t'));
        Assert.Contains(sourceRows[9].Descendants("sub"), subscript => subscript.Value == "t");
        Assert.Contains(sourceRows[11].Descendants("sup"), superscript => superscript.Value == "2");
        Assert.Contains('√', sourceRows[14].Value);
        Assert.True(sourceRows[14].Value.IndexOf('√') < sourceRows[14].Value.LastIndexOf('v'));
        Assert.NotEmpty(figure.Descendants("sub"));
        Assert.NotEmpty(figure.Descendants("sup"));
        Assert.Empty(dom.Descendants("hr"));
        Assert.DoesNotContain(dom.Descendants("p"), paragraph =>
            paragraph.Value.StartsWith("Require:", StringComparison.Ordinal));

        XElement replacementProse = Assert.Single(dom.Descendants("p"), paragraph =>
            HasClass(paragraph, "pdf-semantic-paragraph") &&
            paragraph.Value.EndsWith("with the following lines:", StringComparison.Ordinal));
        Assert.DoesNotContain('√', replacementProse.Value);
        Assert.DoesNotContain('←', replacementProse.Value);
        XElement replacementFormula = Assert.Single(ElementsByClass(dom, "pdf-semantic-formula"));
        Assert.Equal("div", replacementFormula.Name.LocalName);
        Assert.Equal("math", replacementFormula.Attribute("role")?.Value);
        Assert.Equal(
            "αt = α · √1 − β2t/(1 − β1t) and θt ← θt−1 − αt · mt/(√vt + ε̂).",
            replacementFormula.Attribute("aria-label")?.Value);
        Assert.NotEmpty(replacementFormula.Descendants("span"));
        Assert.Contains(replacementFormula, replacementProse.ElementsAfterSelf());
        Assert.DoesNotContain(dom.Descendants("p"), paragraph =>
            paragraph.Value.Trim().All(character => char.IsWhiteSpace(character) || character is '·' or '−' or '←'));

        Dictionary<string, string> style = ParseStyle(figure.Attribute("style")?.Value ?? "");
        Assert.Contains("--pdf-semantic-algorithm-top-rule-width", style.Keys);
        Assert.Contains("--pdf-semantic-algorithm-caption-rule-width", style.Keys);
        Assert.Contains("--pdf-semantic-algorithm-bottom-rule-width", style.Keys);
        Assert.Contains(".pdf-semantic-algorithm-row > code", html.Css, StringComparison.Ordinal);
        Assert.Contains("white-space: pre-wrap", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_AdamPageTwo_BrowserTextRestoresProseBoundariesAndDehyphenation()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("arxiv-adam-page-2.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);
        string prose = string.Join(" ", dom.Descendants("p").Select(static paragraph => paragraph.Value));

        Assert.Contains("careful choice of stepsizes", prose, StringComparison.Ordinal);
        Assert.Contains("parameter space at timestep t", prose, StringComparison.Ordinal);
        Assert.Contains("noisy objective function", prose, StringComparison.Ordinal);
        Assert.DoesNotContain("ofstepsizes", prose, StringComparison.Ordinal);
        Assert.DoesNotContain("attimestep", prose, StringComparison.Ordinal);
        Assert.DoesNotContain("objec-tive", prose, StringComparison.Ordinal);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync();
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);
        IReadOnlyList<string> browserParagraphs = await browserPage
            .Locator("p.pdf-semantic-paragraph")
            .AllInnerTextsAsync();
        string browserProse = string.Join(" ", browserParagraphs);

        Assert.Contains("careful choice of stepsizes", browserProse, StringComparison.Ordinal);
        Assert.Contains("parameter space at timestep t", browserProse, StringComparison.Ordinal);
        Assert.Contains("noisy objective function", browserProse, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_AdamPageTwo_AlgorithmGeometryIsStableAtDesktopAndNarrowWidths()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("arxiv-adam-page-2.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync();
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        foreach (int width in new[] { 1000, 360 })
        {
            await browserPage.SetViewportSizeAsync(width, 900);
            double[] geometry = await browserPage.EvaluateAsync<double[]>(
                """
                () => {
                  const figure = document.querySelector("figure.pdf-semantic-algorithm");
                  const flow = document.querySelector(".pdf-semantic-flow");
                  const caption = figure.querySelector("figcaption");
                  const rows = Array.from(figure.querySelectorAll(".pdf-semantic-algorithm-row"));
                  const codes = rows.map(row => row.querySelector(":scope > code").getBoundingClientRect());
                  const figureBox = figure.getBoundingClientRect();
                  const flowBox = flow.getBoundingClientRect();
                  const style = getComputedStyle(figure);
                  const captionStyle = getComputedStyle(caption);
                  const ordered = codes.every((box, index) => index === 0 || box.top >= codes[index - 1].bottom - 0.5);
                  const formula = document.querySelector(".pdf-semantic-formula");
                  const formulaBox = formula.getBoundingClientRect();
                  const formulaRuns = Array.from(formula.querySelectorAll(".pdf-semantic-formula-run"));
                  const runBoxes = formulaRuns.map(run => run.getBoundingClientRect());
                  const prose = Array.from(document.querySelectorAll("p.pdf-semantic-paragraph"))
                    .find(paragraph => paragraph.textContent.endsWith("with the following lines:"));
                  const nextHeading = Array.from(document.querySelectorAll(".pdf-semantic-element"))
                    .find(element => element.textContent.includes("ADAM’S UPDATE RULE"));
                  const byText = text => formulaRuns
                    .filter(run => run.textContent === text)
                    .sort((first, second) => first.getBoundingClientRect().left - second.getBoundingClientRect().left);
                  const alphas = byText("α");
                  const dots = byText("·");
                  const radicals = byText("√");
                  const ones = byText("1");
                  const minuses = byText("−");
                  const betas = byText("β");
                  const thetas = byText("θ");
                  const arrows = byText("←");
                  const visualFormulaOrder =
                    alphas.length >= 2 && dots.length >= 1 && radicals.length >= 1 &&
                    ones.length >= 1 && minuses.length >= 1 && betas.length >= 1 &&
                    thetas.length >= 2 && arrows.length === 1 &&
                    alphas[1].getBoundingClientRect().left < dots[0].getBoundingClientRect().left &&
                    dots[0].getBoundingClientRect().left < radicals[0].getBoundingClientRect().left &&
                    radicals[0].getBoundingClientRect().left < ones[0].getBoundingClientRect().left &&
                    ones[0].getBoundingClientRect().left < minuses[0].getBoundingClientRect().left &&
                    minuses[0].getBoundingClientRect().left < betas[0].getBoundingClientRect().left &&
                    thetas[0].getBoundingClientRect().left < arrows[0].getBoundingClientRect().left &&
                    arrows[0].getBoundingClientRect().left < thetas[1].getBoundingClientRect().left;
                  return [
                    document.documentElement.scrollWidth,
                    innerWidth,
                    figureBox.left,
                    figureBox.right,
                    flowBox.left,
                    flowBox.right,
                    parseFloat(style.borderTopWidth),
                    parseFloat(captionStyle.borderBottomWidth),
                    parseFloat(style.borderBottomWidth),
                    ordered ? 1 : 0,
                    figure.scrollWidth <= figure.clientWidth + 1 ? 1 : 0,
                    codes[0].left,
                    codes[4].left,
                    codes[8].left,
                    formulaBox.left,
                    formulaBox.right,
                    formulaBox.top,
                    formulaBox.bottom,
                    prose.getBoundingClientRect().bottom,
                    nextHeading.getBoundingClientRect().top,
                    formulaRuns.length,
                    visualFormulaOrder ? 1 : 0,
                    Math.min(...runBoxes.map(box => box.left)),
                    Math.max(...runBoxes.map(box => box.right)),
                    formula.scrollWidth,
                    formula.clientWidth,
                    getComputedStyle(formula).overflowX === "auto" ? 1 : 0
                  ];
                }
                """);

            Assert.True(geometry[0] <= geometry[1] + 1, $"viewport {width} overflowed by {geometry[0] - geometry[1]:0.##}px");
            Assert.True(geometry[2] >= geometry[4] - 1);
            Assert.True(geometry[3] <= geometry[5] + 1);
            Assert.All(geometry[6..9], border => Assert.True(border > 0));
            Assert.Equal(1, geometry[9]);
            Assert.Equal(1, geometry[10]);
            Assert.True(geometry[12] >= geometry[11] + 5);
            Assert.True(geometry[13] >= geometry[12] + 5);
            Assert.True(geometry[14] >= geometry[4] - 1);
            Assert.True(geometry[15] <= geometry[5] + 1);
            Assert.True(geometry[16] >= geometry[18] - 1);
            Assert.True(geometry[17] <= geometry[19] + 1);
            Assert.True(geometry[20] > 0);
            Assert.Equal(1, geometry[21]);
            Assert.True(geometry[22] >= geometry[14] - 1);
            Assert.Equal(1, geometry[26]);
            if (width == 1000)
            {
                Assert.True(geometry[23] <= geometry[15] + 1);
                Assert.True(geometry[24] <= geometry[25] + 1);
            }
            else
            {
                Assert.True(geometry[24] > geometry[25]);
            }
        }
    }

    [Fact]
    public void Convert_SemanticCode_FullPageVectorBackdropStillUsesFixedLayoutFallback()
    {
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
            CreateSemanticCodeFixtureLines(),
            [CreateSemanticCalloutPath(new PdfLayoutRectangle(0f, 0f, 612f, 792f))]);
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        Assert.Contains(semanticPage.Elements, static element =>
            element.Kind == PdfSemanticElementKind.CodeBlock);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Single(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.Empty(dom.Descendants("pre"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsPageBreakFootnoteContinuationInOneListItem()
    {
        PdfLayoutDocument layout = CreateCrossPageFootnoteLayoutFixture();
        PdfSemanticDocument semantic = PdfSemanticExtractor.Extract(layout);
        PdfSemanticElement firstFragment = Assert.Single(semantic.Pages[0].Elements, static element =>
            element.Kind == PdfSemanticElementKind.Footnote);
        PdfSemanticElement continuation = Assert.Single(semantic.Pages[1].Elements, static element =>
            element.Kind == PdfSemanticElementKind.Footnote);

        Assert.Equal("*", firstFragment.Note!.Marker);
        Assert.True(firstFragment.Note.ContinuesOnNextPage);
        Assert.Equal("*", continuation.Note!.Marker);
        Assert.True(continuation.Note.ContinuesPreviousNote);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-semantic-layout-fallback-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-line-grid"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-columns"));
        XElement section = Assert.Single(ElementsByClass(dom, "pdf-semantic-footnotes"));
        Assert.Equal("section", section.Name.LocalName);
        Assert.Empty(section.Ancestors("aside"));
        Assert.Empty(section.Ancestors("p"));
        string labelId = Assert.IsType<XAttribute>(section.Attribute("aria-labelledby")).Value;
        Assert.Equal("Footnotes", Assert.Single(section.Elements(), element =>
            element.Attribute("id")?.Value == labelId).Value);
        XElement list = Assert.Single(section.Elements("ol"));
        Assert.Empty(list.Ancestors("p"));
        XElement note = Assert.Single(list.Elements("li"));
        Assert.Equal("page-1-fn-asterisk", note.Attribute("id")?.Value);
        Assert.Contains("A note starts near the page boundary and", note.Value, StringComparison.Ordinal);
        Assert.Contains("continues on the next page.", note.Value, StringComparison.Ordinal);
        Assert.Single(note.Descendants(), element =>
            HasClass(element, "pdf-semantic-note-continuation") &&
            element.Attribute("data-source-page")?.Value == "2");

        XElement[] references = dom.Descendants("a")
            .Where(link => HasClass(link, "pdf-semantic-footnote-ref"))
            .ToArray();
        Assert.Equal(2, references.Length);
        Assert.All(references, reference => Assert.Equal("#page-1-fn-asterisk", reference.Attribute("href")?.Value));
        Assert.Equal(
            references.Select(reference => "#" + reference.Parent!.Attribute("id")!.Value),
            note.Descendants("a")
                .Where(link => HasClass(link, "pdf-semantic-footnote-backref"))
                .Select(link => link.Attribute("href")?.Value));
    }

    [Fact]
    public void Convert_ScientificFrontMatter_PreservesSourceWidthRowsAndSpacingWithoutWideningQuotation()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            CreateScientificFrontMatterLayoutFixture(),
            new PdfHtmlOptions { TextMode = PdfHtmlTextMode.Semantic });
        XDocument dom = ParseHtml(html.Html);

        XElement frontMatter = Assert.Single(ElementsByClass(dom, "pdf-semantic-front-matter"));
        Assert.Contains("pdf-semantic-align-center", frontMatter.Attribute("class")?.Value);
        Assert.Contains("† Department of Applied Mathematics", frontMatter.Value, StringComparison.Ordinal);
        Assert.Contains("‡ Center for Computational Science", frontMatter.Value, StringComparison.Ordinal);
        Assert.Contains("§ Institute for Scientific Computing", frontMatter.Value, StringComparison.Ordinal);
        Assert.EndsWith("WWW home page: https://example.edu/research", frontMatter.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Abstract", frontMatter.Value, StringComparison.Ordinal);

        Dictionary<string, string> frontMatterStyle = ParseStyle(frontMatter.Attribute("style")?.Value ?? "");
        Assert.Equal(440f, ParsePoints(frontMatterStyle["--pdf-semantic-front-matter-width"]));
        Assert.Equal(28f, ParsePoints(frontMatterStyle["--pdf-semantic-front-matter-gap-after"]));
        XElement[] sourceRows = frontMatter.Elements()
            .Where(element => HasClass(element, "pdf-semantic-line"))
            .ToArray();
        Assert.Equal(6, sourceRows.Length);
        Assert.Null(sourceRows[0].Attribute("style"));
        Assert.True(ParsePoints(ParseStyle(sourceRows[1].Attribute("style")?.Value ?? "")["margin-top"]) > 12f);
        Assert.True(ParsePoints(ParseStyle(sourceRows[^1].Attribute("style")?.Value ?? "")["margin-top"]) > 10f);

        XElement abstractParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), element =>
            element.Value.StartsWith("Abstract. This study", StringComparison.Ordinal));
        Assert.Contains(frontMatter, abstractParagraph.NodesBeforeSelf());

        XElement quotation = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), element =>
            element.Value.StartsWith("A narrow quotation remains", StringComparison.Ordinal));
        Assert.Contains("pdf-semantic-align-center", quotation.Attribute("class")?.Value);
        Assert.DoesNotContain("pdf-semantic-front-matter", quotation.Attribute("class")?.Value ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("pdf-semantic-measured-width", quotation.Attribute("class")?.Value ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("--pdf-semantic-width", quotation.Attribute("style")?.Value ?? "", StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-front-matter", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticTextMode_EmitsArxivVariationTableSpans()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludeLinks = false,
            IncludePaths = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        XDocument dom = ParseHtml(html.Html);

        XElement[] tableCaptions = dom.Descendants("caption")
            .Where(static caption => caption.Value.StartsWith("Table ", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(4, tableCaptions.Length);
        Assert.Equal(
            ["Table 1:", "Table 2:", "Table 3:", "Table 4:"],
            tableCaptions.Select(static caption => caption.Value[..8]).ToArray());
        Assert.All(tableCaptions, caption =>
        {
            Assert.Equal("table", caption.Parent?.Name.LocalName);
            Assert.Same(caption, caption.Parent!.Elements().First());
            Assert.True(HasClass(caption, "pdf-semantic-table-caption-above"));
            Assert.True(HasClass(caption, "pdf-semantic-table-caption-align-left"));
            Assert.Null(caption.Parent.Attribute("aria-label"));
            Dictionary<string, string> style = ParseStyle(caption.Attribute("style")?.Value ?? "");
            Assert.Contains("--pdf-semantic-table-caption-width", style);
            Assert.Contains("--pdf-semantic-table-caption-offset", style);
            Assert.Contains("--pdf-semantic-table-caption-gap", style);
        });
        Assert.DoesNotContain(dom.Descendants("p"), static paragraph =>
            paragraph.Value.StartsWith("Table 1:", StringComparison.Ordinal) ||
            paragraph.Value.StartsWith("Table 2:", StringComparison.Ordinal) ||
            paragraph.Value.StartsWith("Table 3:", StringComparison.Ordinal) ||
            paragraph.Value.StartsWith("Table 4:", StringComparison.Ordinal));
        foreach (string label in new[] { "Table 1:", "Table 2:", "Table 3:", "Table 4:" })
        {
            Assert.Single(Regex.Matches(html.Html, Regex.Escape(label)).Cast<Match>());
        }

        XElement variationTable = Assert.Single(dom.Descendants("table"), table =>
            table.Value.Contains("Pdrop", StringComparison.Ordinal) &&
            table.Value.Contains("positional embedding instead of sinusoids", StringComparison.Ordinal));
        XElement groupA = Assert.Single(variationTable.Descendants("th"), cell => cell.Value.Trim() == "(A)");
        Assert.Equal("rowgroup", groupA.Attribute("scope")?.Value);
        Assert.Equal("4", groupA.Attribute("rowspan")?.Value);
        Assert.Contains("pdf-semantic-table-row-group-header", groupA.Attribute("class")?.Value);

        XElement groupB = Assert.Single(variationTable.Descendants("th"), cell => cell.Value.Trim() == "(B)");
        Assert.Equal("2", groupB.Attribute("rowspan")?.Value);
        XElement groupC = Assert.Single(variationTable.Descendants("th"), cell => cell.Value.Trim() == "(C)");
        Assert.Equal("7", groupC.Attribute("rowspan")?.Value);
        XElement groupD = Assert.Single(variationTable.Descendants("th"), cell => cell.Value.Trim() == "(D)");
        Assert.Equal("4", groupD.Attribute("rowspan")?.Value);

        XElement descriptorCell = Assert.Single(variationTable.Descendants("td"), cell =>
            cell.Value.Contains("positional embedding instead of sinusoids", StringComparison.Ordinal));
        Assert.Equal("9", descriptorCell.Attribute("colspan")?.Value);
        Assert.DoesNotContain(variationTable.Descendants("tr"), row =>
            row.Elements().Count() == 1 &&
            row.Value.Trim() is "(A)" or "(B)" or "(D)");
        Assert.Contains(".pdf-semantic-table td[colspan]", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table-row-group-header", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table-caption-below", html.Css, StringComparison.Ordinal);
        Assert.Contains("caption-side: bottom", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table-caption-align-left", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table-caption-align-center", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table-caption-align-right", html.Css, StringComparison.Ordinal);
        Assert.Contains("text-align: start", html.Css, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_SemanticTableCaption_AppliesConfidentSourceAlignmentInBrowser()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            CreateSemanticTableCaptionAlignmentLayoutFixture(),
            new PdfHtmlOptions { TextMode = PdfHtmlTextMode.Semantic });
        XDocument dom = ParseHtml(html.Html);
        XElement[] captions = dom.Descendants("caption")
            .Where(static caption => caption.Value.StartsWith("Table ", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(3, captions.Length);
        Assert.True(HasClass(captions[0], "pdf-semantic-table-caption-align-left"));
        Assert.True(HasClass(captions[1], "pdf-semantic-table-caption-align-center"));
        Assert.True(HasClass(captions[2], "pdf-semantic-table-caption-align-right"));

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync();
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        string[] computedAlignments = await browserPage.EvaluateAsync<string[]>(
            """
            () => Array.from(document.querySelectorAll("caption.pdf-semantic-table-caption"))
              .map(caption => {
                const label = caption.textContent.trim().match(/^Table \d+:/)[0];
                const content = caption.querySelector(".pdf-semantic-table-caption-content");
                const captionStyle = getComputedStyle(caption);
                const contentStyle = getComputedStyle(content);
                return `${label}|${captionStyle.textAlign}|${captionStyle.textAlignLast}|${contentStyle.textAlign}|${contentStyle.textAlignLast}`;
              })
            """);

        Assert.Equal(
            [
                "Table 7:|left|left|left|left",
                "Table 8:|center|center|center|center",
                "Table 9:|right|right|right|right"
            ],
            computedAlignments);
    }

    [Fact]
    public void Convert_SemanticTableCaption_PreservesRichLinkGeometryAndStableHeadingId()
    {
        PdfLayoutDocument layout = CreateSemanticTableCaptionLayoutFixture();
        PdfHtmlDocument firstHtml = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        PdfHtmlDocument secondHtml = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        XDocument first = ParseHtml(firstHtml.Html);
        XDocument second = ParseHtml(secondHtml.Html);

        XElement table = Assert.Single(first.Descendants("table"), static table =>
            table.Value.Contains("Alpha", StringComparison.Ordinal) &&
            table.Value.Contains("Outcome", StringComparison.Ordinal));
        XElement caption = Assert.Single(table.Elements("caption"));
        Assert.Same(caption, table.Elements().First());
        Assert.Equal("Table 7: Linked benchmark details.", caption.Value);
        Assert.True(HasClass(caption, "pdf-semantic-table-caption-above"));
        Assert.Null(table.Attribute("aria-label"));

        XElement link = Assert.Single(caption.Descendants("a"));
        Assert.Equal("https://example.test/benchmark", link.Attribute("href")?.Value);
        Assert.True(HasClass(link, "pdf-semantic-link"));
        Assert.Contains(link.Descendants("strong"), static strong =>
            strong.Value == "Linked benchmark");
        Dictionary<string, string> captionStyle = ParseStyle(caption.Attribute("style")?.Value ?? "");
        Assert.Contains("--pdf-semantic-table-caption-width", captionStyle);
        Assert.Contains("--pdf-semantic-table-caption-offset", captionStyle);
        Assert.Contains("--pdf-semantic-table-caption-gap", captionStyle);
        Assert.DoesNotContain(first.Descendants("p"), static paragraph =>
            paragraph.Value.Contains("Table 7:", StringComparison.Ordinal));

        XElement firstHeading = Assert.Single(first.Descendants(), static element =>
            element.Name.LocalName.StartsWith("h", StringComparison.Ordinal) &&
            element.Value == "2 Results");
        XElement secondHeading = Assert.Single(second.Descendants(), static element =>
            element.Name.LocalName.StartsWith("h", StringComparison.Ordinal) &&
            element.Value == "2 Results");
        Assert.False(string.IsNullOrWhiteSpace(firstHeading.Attribute("id")?.Value));
        Assert.Equal(firstHeading.Attribute("id")?.Value, secondHeading.Attribute("id")?.Value);
    }

    [Fact]
    public void Convert_SemanticTableWithCellFills_UsesOneTableAndPreservesBackgrounds()
    {
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            CreateFilledSemanticTableLayoutFixture(),
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            });
        XDocument dom = ParseHtml(html.Html);

        XElement table = Assert.Single(dom.Descendants("table"), element =>
            element.Value.Contains("Access Control", StringComparison.Ordinal));
        Assert.Empty(table.Elements("thead"));
        XElement body = Assert.Single(table.Elements("tbody"));
        Assert.Equal(4, body.Elements("tr").Count());
        Assert.Equal(12, body.Descendants("td").Count());
        Assert.Single(body.Descendants("td"), cell => cell.Value.Trim() == "Access Control");
        Assert.All(body.Descendants("td"), cell =>
            Assert.Contains("background-color:rgba(", cell.Attribute("style")?.Value, StringComparison.Ordinal));
        XElement lastRowBlankCell = body.Elements("tr").Last().Elements("td").ElementAt(1);
        Assert.True(string.IsNullOrWhiteSpace(lastRowBlankCell.Value));
        Assert.Contains("background-color:rgba(217,217,217,1)", lastRowBlankCell.Attribute("style")?.Value);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.DoesNotContain(dom.Descendants(), element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null);
    }

    [Fact]
    public void Convert_SemanticTable_UsesBodyFontInsteadOfBoldHeaderFont()
    {
        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(
            CreateWideHorizontalRuleTableLayoutFixture(),
            new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);
        XElement table = Assert.Single(dom.Descendants("table"));

        Assert.True(HasClass(table, "pdf-font-times-roman"));
        Assert.False(HasClass(table, "pdf-font-times-bold"));
        Assert.All(table.Elements("thead").Descendants("th"), static cell =>
            Assert.True(HasClass(cell, "pdf-semantic-bold")));
        Assert.All(table.Elements("tbody").Descendants("td"), static cell =>
            Assert.False(HasClass(cell, "pdf-semantic-bold")));
    }

    [Fact]
    public void Convert_SemanticInvoiceForm_PreservesSourceHeadingAndColumnAnchors()
    {
        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(
            CreateSemanticInvoiceFormLayoutFixture(),
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            }).Html);

        XElement heading = Assert.Single(dom.Descendants("h1"), static element => element.Value == "Invoice");
        Assert.True(
            HasClass(heading, "pdf-semantic-source-positioned-heading"),
            heading.ToString(SaveOptions.DisableFormatting));
        Assert.Single(heading.DescendantsAndSelf(), element =>
            HasClass(element, "pdf-semantic-source-positioned-heading-content"));
        Dictionary<string, string> headingStyle = ParseStyle(heading.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePoints(headingStyle["--pdf-semantic-source-positioned-width"]), 520f, 530f);
        Assert.InRange(ParsePercent(headingStyle["--pdf-semantic-source-positioned-offset"]), 53f, 56f);

        XElement table = Assert.Single(dom.Descendants("table"));
        Assert.True(HasClass(table, "pdf-semantic-source-tracked-columns"));
        Assert.Empty(table.Elements("thead"));
        XElement[] columns = Assert.Single(table.Elements("colgroup")).Elements("col").ToArray();
        Assert.Equal(3, columns.Length);
        Assert.InRange(ParsePercent(ParseStyle(columns[0].Attribute("style")?.Value ?? "")["width"]), 53f, 56f);
        XElement firstCell = Assert.Single(table.Elements("tbody").Elements("tr").First().Elements("td"),
            static cell => cell.Value == "CUSTOMER NAME");
        Assert.True(HasClass(firstCell, "pdf-semantic-table-cell-align-left"));
        Assert.False(HasClass(firstCell, "pdf-semantic-bold"));
    }

    [Fact]
    public async Task Convert_WideHorizontalRuleTable_RendersAlignedNativeColumnsInBrowser()
    {
        PdfLayoutDocument layout = CreateWideHorizontalRuleTableLayoutFixture();
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        Assert.True(
            semanticPage.Elements.Any(static element => element.Kind == PdfSemanticElementKind.Table),
            string.Join(" | ", semanticPage.Elements.Select(static element => $"{element.Kind}: {element.Text}")));
        PdfHtmlDocument html = PdfHtmlConverter.Convert(
            layout,
            new PdfHtmlOptions
            {
                TextMode = PdfHtmlTextMode.Semantic,
                SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
            });
        XDocument dom = ParseHtml(html.Html);

        XElement table = Assert.Single(dom.Descendants("table"));
        XElement header = Assert.Single(table.Elements("thead"));
        Assert.Equal(
            ["Release", "Date", "Description"],
            header.Descendants("th").Select(static cell => cell.Value));
        XElement body = Assert.Single(table.Elements("tbody"));
        Assert.Equal(2, body.Elements("tr").Count());
        Assert.Equal(
            ["1", "21/06/2019", "First release"],
            body.Elements("tr").First().Elements("td").Select(static cell => cell.Value));
        Assert.Equal(
            "Updated obsolescence statement and electrical specification",
            body.Elements("tr").Last().Elements("td").Last().Value);
        Assert.Contains(dom.Descendants("p"), static paragraph =>
            paragraph.Value == "Closing prose remains outside the ruled table.");

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 1200 }
        });
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        LocatorBoundingBoxResult pageBox = await browserPage.Locator(".pdf-semantic-document-flow").BoundingBoxAsync()
            ?? throw new InvalidOperationException("Rendered semantic page flow was not measurable.");
        LocatorBoundingBoxResult tableBox = await browserPage.Locator("table.pdf-semantic-table").BoundingBoxAsync()
            ?? throw new InvalidOperationException("Rendered table was not measurable.");
        Assert.InRange(tableBox.Width / pageBox.Width, 0.58d, 0.72d);

        double[][] leftEdges = await browserPage.EvaluateAsync<double[][]>(
            """
            () => Array.from(document.querySelectorAll("table.pdf-semantic-table tr"))
              .map(row => Array.from(row.cells).map(cell => cell.getBoundingClientRect().left))
            """);
        Assert.Equal(3, leftEdges.Length);
        Assert.All(leftEdges, static row => Assert.Equal(3, row.Length));
        for (int column = 0; column < 3; column++)
        {
            Assert.All(leftEdges.Skip(1), row => Assert.InRange(Math.Abs(row[column] - leftEdges[0][column]), 0d, 1d));
        }

        string[] borderStyles = await browserPage.EvaluateAsync<string[]>(
            """
            () => Array.from(document.querySelectorAll("table.pdf-semantic-table tr"))
              .map(row => getComputedStyle(row.cells[0]).borderBottomStyle)
            """);
        Assert.All(borderStyles, static style => Assert.NotEqual("none", style));
    }

    [Fact]
    public void Convert_SemanticTextMode_ReservesGraphicRegionsAndPromotesFlowRulesToCss()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeLinks = false
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });
        XDocument dom = ParseHtml(html.Html);

        XElement firstPage = Assert.Single(dom.Descendants("section"), section =>
            section.Attribute("id")?.Value == "page-1");
        Assert.DoesNotContain(firstPage.Descendants(), element => HasClass(element, "pdf-vector-layer"));
        Assert.Empty(firstPage.Descendants("hr"));
        XElement title = Assert.Single(firstPage.Descendants("h1"), heading => HasClass(heading, "pdf-semantic-title"));
        Assert.True(HasClass(title, "pdf-semantic-title-rule-top"));
        Assert.True(HasClass(title, "pdf-semantic-title-rule-bottom"));
        Dictionary<string, string> titleStyle = ParseStyle(title.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePoints(titleStyle["--pdf-title-rule-top-thickness"]), 3.9f, 4.1f);
        Assert.InRange(ParsePoints(titleStyle["--pdf-title-rule-bottom-thickness"]), 0.9f, 1.1f);
        Assert.Contains("border-top: var(--pdf-title-rule-top-thickness", html.Css, StringComparison.Ordinal);
        Assert.Contains("border-bottom: var(--pdf-title-rule-bottom-thickness", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-footnotes::before", html.Css, StringComparison.Ordinal);
        XElement footnoteSection = Assert.Single(firstPage.Descendants(), element => HasClass(element, "pdf-semantic-footnotes"));
        Dictionary<string, string> footnoteRuleStyle = ParseStyle(footnoteSection.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePoints(footnoteRuleStyle["--pdf-footnote-rule-width"]), 140f, 146f);
        Assert.InRange(ParsePoints(footnoteRuleStyle["--pdf-footnote-rule-thickness"]), 0.3f, 0.5f);
        Assert.Equal("#000000", footnoteRuleStyle["--pdf-footnote-rule-color"]);
        Assert.DoesNotContain(dom.Descendants("h1").Where(heading =>
                heading.Value.Contains("Input-Input Layer5", StringComparison.Ordinal)),
            heading => HasClass(heading, "pdf-semantic-title"));

        XElement[] figureSpaces = ElementsByClass(dom, "pdf-semantic-figure-space").ToArray();
        Assert.True(figureSpaces.Length >= 2);
        Assert.All(figureSpaces, figure =>
        {
            Dictionary<string, string> style = ParseStyle(figure.Attribute("style")?.Value ?? "");
            Assert.True(ParsePoints(style["height"]) >= 30f);
        });

        XElement figure1Caption = Assert.Single(ElementsByClass(dom, "pdf-semantic-caption"), paragraph =>
            paragraph.Value == "Figure 1: The Transformer - model architecture.");
        Assert.Contains("pdf-semantic-align-center", figure1Caption.Attribute("class")?.Value);
        XElement figure4Caption = Assert.Single(ElementsByClass(dom, "pdf-semantic-caption"), paragraph =>
            paragraph.Value.StartsWith("Figure 4: Two attention heads", StringComparison.Ordinal));
        Assert.DoesNotContain("pdf-semantic-align-center", figure4Caption.Attribute("class")?.Value ?? "");

        XElement fourthPage = Assert.Single(dom.Descendants("section"), section =>
            section.Attribute("id")?.Value == "page-4");
        XElement flow = Assert.Single(fourthPage.Elements("article"), article => HasClass(article, "pdf-semantic-flow"));
        XElement[] flowChildren = flow.Elements().ToArray();
        XElement attentionLabels = Assert.Single(flowChildren, element =>
            HasClass(element, "pdf-semantic-line-row") &&
            element.Value.Contains("Scaled Dot-Product Attention", StringComparison.Ordinal) &&
            element.Value.Contains("Multi-Head Attention", StringComparison.Ordinal));
        XElement[] labelLines = attentionLabels.Elements("span").ToArray();
        Assert.Equal(new[] { "Scaled Dot-Product Attention", "Multi-Head Attention" }, labelLines.Select(static line => line.Value).ToArray());
        Assert.Contains("pdf-semantic-align-center", attentionLabels.Attribute("class")?.Value);
        Dictionary<string, string> attentionLabelStyle = ParseStyle(attentionLabels.Attribute("style")?.Value ?? "");
        Assert.Equal("2", attentionLabelStyle["--pdf-semantic-line-count"]);
        int labelIndex = Array.IndexOf(flowChildren, attentionLabels);
        int figureSpaceIndex = Array.FindIndex(flowChildren, element => HasClass(element, "pdf-semantic-figure-space"));
        Assert.True(labelIndex >= 0 && figureSpaceIndex > labelIndex);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsNativeThematicBreakWithoutDuplicateVector()
    {
        PdfLayoutColor color = new(0.2f, 0.4f, 0.6f, 1f, "DeviceRGB");
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            CreateScientificFixtureLine("Leading prose keeps this focused fixture in semantic flow mode.", 72f, 40f, 390f),
            CreateScientificFixtureLine("Its continuation establishes the page's ordinary top margin.", 72f, 52f, 360f),
            CreateScientificFixtureLine("Opening prose establishes the ordinary page measure and rhythm.", 72f, 72f, 420f),
            CreateScientificFixtureLine("A second line completes the introductory flow region.", 72f, 84f, 350f),
            CreateScientificFixtureLine("The first discussion region occupies its own natural-flow block.", 72f, 118f, 410f),
            CreateScientificFixtureLine("Its continuation closes before the visual transition.", 72f, 130f, 330f),
            CreateScientificFixtureLine("A distinct discussion region begins after the visual transition.", 72f, 214f, 410f),
            CreateScientificFixtureLine("The following line confirms ordinary content has resumed.", 72f, 226f, 360f)
        ],
        [CreateSemanticRulePath(0, 180f, 172f, 432f, 172f, 2.25f, color)]);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);
        XElement thematicBreak = Assert.Single(dom.Descendants("hr"));
        Dictionary<string, string> style = ParseStyle(thematicBreak.Attribute("style")?.Value ?? "");

        Assert.True(HasClass(thematicBreak, "pdf-semantic-thematic-break"));
        Assert.Equal("0", thematicBreak.Attribute("data-source-path-index")?.Value);
        Assert.Equal(252f, ParsePoints(thematicBreak.Attribute("data-source-width")?.Value ?? ""));
        Assert.InRange(ParsePercent(style["--pdf-thematic-break-width"]), 63.63f, 63.64f);
        Assert.Equal(2.25f, ParsePoints(style["--pdf-thematic-break-thickness"]));
        Assert.Equal("rgba(51,102,153,1)", style["--pdf-thematic-break-color"]);
        Assert.Equal("center", style["--pdf-thematic-break-alignment"]);
        Assert.DoesNotContain("position", thematicBreak.Attribute("style")?.Value ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(dom.Descendants(), element =>
            element.Name.LocalName == "path" &&
            element.Attribute("data-path-index")?.Value == "0");

        XElement[] siblings = thematicBreak.Parent!.Elements().ToArray();
        int breakIndex = Array.IndexOf(siblings, thematicBreak);
        Assert.True(breakIndex > 0 && breakIndex < siblings.Length - 1);
        Assert.True(HasClass(siblings[breakIndex - 1], "pdf-semantic-paragraph"));
        Assert.True(HasClass(siblings[breakIndex + 1], "pdf-semantic-paragraph"));

        Match cssRule = Regex.Match(
            html.Css,
            @"\.pdf-semantic-thematic-break\s*\{(?<body>[^}]*)\}",
            RegexOptions.CultureInvariant);
        Assert.True(cssRule.Success);
        Assert.Contains("border-top: var(--pdf-thematic-break-thickness", cssRule.Groups["body"].Value);
        Assert.DoesNotContain("position", cssRule.Groups["body"].Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_PreservesCoverTitleCompositionWithoutInventedRules()
    {
        using PDDocument document = CreateCoverTitleCompositionDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement titleRegion = Assert.Single(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Heading &&
            element.HeadingLevel == 1 &&
            element.Text.Contains("Designing Secure Systems", StringComparison.Ordinal));

        Assert.Equal(3, titleRegion.Lines.Count);
        Assert.Equal(
            ["Designing Secure Systems", "Across Public Networks", "For Modern Operations"],
            titleRegion.Lines.Select(static line => line.Text.Trim()).ToArray());

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement title = Assert.Single(dom.Descendants("h1"), heading => HasClass(heading, "pdf-semantic-title"));
        Assert.True(HasClass(title, "pdf-semantic-align-right"));
        Assert.False(HasClass(title, "pdf-semantic-title-rule-top"));
        Assert.False(HasClass(title, "pdf-semantic-title-rule-bottom"));
        Assert.Equal(3, title.Elements("span").Count(element => HasClass(element, "pdf-semantic-line")));
        Assert.DoesNotContain("--pdf-title-rule-", title.Attribute("style")?.Value ?? "", StringComparison.Ordinal);

        XElement coverRegion = Assert.Single(ElementsByClass(dom, "pdf-semantic-cover-region"));
        XElement decorationLayer = Assert.Single(coverRegion.Elements(), element =>
            HasClass(element, "pdf-semantic-cover-decoration-layer"));
        Assert.Equal(2, decorationLayer.Descendants().Count(static element => element.Name.LocalName == "img"));
        Assert.Single(decorationLayer.Descendants(), element =>
            element.Name.LocalName == "path" && element.Attribute("data-path-index") != null);
        Dictionary<string, string> coverStyle = ParseStyle(coverRegion.Attribute("style")?.Value ?? "");
        Assert.Equal(612f, ParsePoints(coverStyle["--pdf-semantic-cover-width"]));
        Assert.Equal(792f, ParsePoints(coverStyle["--pdf-semantic-cover-height"]));
        Assert.Equal(2, html.Assets.Count(asset => asset.RelativePath.Contains("page-1-image", StringComparison.Ordinal)));

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 816,
                Height = 1200
            }
        });
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);
        double[] coverTextRightEdges = await browserPage.EvaluateAsync<double[]>(
            """
            () => {
              const textRight = element => {
                const range = document.createRange();
                range.selectNodeContents(element);
                const right = range.getBoundingClientRect().right;
                range.detach();
                return right;
              };
              const coverText = Array.from(document.querySelectorAll("#page-1 + .pdf-semantic-cover-region .pdf-semantic-cover-region-element"))
                .filter(element => element.getBoundingClientRect().top < 800);
              return coverText.flatMap(element => {
                const lines = Array.from(element.querySelectorAll(":scope > .pdf-semantic-line"));
                return (lines.length === 0 ? [element] : lines).map(textRight);
              });
            }
            """);

        Assert.Equal(10, coverTextRightEdges.Length);
        Assert.All(coverTextRightEdges, right => Assert.InRange(right, 712d, 732d));

        double[] coverTopEdges = await browserPage.EvaluateAsync<double[]>(
            """
            () => {
              const cover = document.querySelector("#page-1 + .pdf-semantic-cover-region");
              const coverTop = cover.getBoundingClientRect().top;
              return [
                cover.querySelector(".pdf-image").getBoundingClientRect().top - coverTop,
                cover.querySelector("header").getBoundingClientRect().top - coverTop,
                cover.querySelector("h1").getBoundingClientRect().top - coverTop
              ];
            }
            """);
        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        PdfSemanticElement header = Assert.Single(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Header);
        Assert.InRange(coverTopEdges[0], layoutPage.Images.Min(static image => image.Bounds.Y) * 4d / 3d - 2d,
            layoutPage.Images.Min(static image => image.Bounds.Y) * 4d / 3d + 2d);
        Assert.InRange(coverTopEdges[1], header.Bounds.Y * 4d / 3d - 2d, header.Bounds.Y * 4d / 3d + 2d);
        Assert.InRange(coverTopEdges[2], titleRegion.Bounds.Y * 4d / 3d - 2d, titleRegion.Bounds.Y * 4d / 3d + 2d);
    }

    [Fact]
    public void Convert_SemanticTextMode_GroupsMixedSizeSameBaselineTitleRuns()
    {
        using PDDocument document = CreateMixedSizeSameBaselineTitleDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludeLinks = false,
            IncludePaths = false
        });
        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        PdfTextLine largeCapLine = Assert.Single(layoutPage.Lines, line =>
            line.Runs.Any(static run => run.FontSize == 22f));
        PdfTextLine[] sourceTitleLines = layoutPage.Lines
            .Where(line => MathF.Abs(line.Bounds.Bottom - largeCapLine.Bounds.Bottom) <= 1f)
            .ToArray();
        Assert.Equal(2, sourceTitleLines.Length);
        Assert.Equal([16f, 22f], sourceTitleLines
            .SelectMany(static line => line.Runs)
            .Select(static run => run.FontSize)
            .Distinct()
            .Order()
            .ToArray());

        PdfSemanticPage semanticPage = Assert.Single(PdfSemanticExtractor.Extract(layout).Pages);
        PdfSemanticElement title = Assert.Single(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Heading &&
            element.Text == "ADAM: A METHOD FOR STOCHASTIC OPTIMIZATION");

        Assert.Equal(1, title.HeadingLevel);
        Assert.Single(title.Lines);
        Assert.Equal([16f, 22f], title.Lines[0].Runs.Select(static run => run.FontSize).Distinct().Order().ToArray());
        Assert.Contains(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Heading && element.Text == "STACKED HEADING ONE");
        Assert.Contains(semanticPage.Elements, element =>
            element.Kind == PdfSemanticElementKind.Heading && element.Text == "STACKED HEADING TWO");

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);
        XElement titleHeading = Assert.Single(dom.Descendants("h1"), heading =>
            HasClass(heading, "pdf-semantic-title") &&
            heading.Value == "ADAM: A METHOD FOR STOCHASTIC OPTIMIZATION");

        Assert.Equal("ADAM: A METHOD FOR STOCHASTIC OPTIMIZATION", titleHeading.Value);
        Assert.True(HasClass(titleHeading, "pdf-font-size-22"));
        Assert.Contains(titleHeading.Descendants(), element => HasClass(element, "pdf-font-size-16"));
        Assert.DoesNotContain("A DAM", titleHeading.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("S TOCHASTIC", titleHeading.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("O PTIMIZATION", titleHeading.Value, StringComparison.Ordinal);
        Assert.Single(dom.Descendants("h2"), heading => heading.Value == "STACKED HEADING ONE");
        Assert.Single(dom.Descendants("h2"), heading => heading.Value == "STACKED HEADING TWO");
    }

    [Fact]
    public void Convert_TransparencyGroups_EmitNestedSvgOpacity()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfLayoutPage attentionVisualizationPage = layout.Pages[12];
        Assert.Contains(attentionVisualizationPage.VectorGroups, group => group.Opacity < 0.1f);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });

        Assert.Contains("<g data-vector-group-index=\"", html.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"pdf-vector-group\"", html.Html, StringComparison.Ordinal);
        Assert.Contains("Attention Visualizations", html.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Input-Input Layer5", html.Html, StringComparison.Ordinal);
        float[] groupOpacities = Regex.Matches(html.Html, "<g data-vector-group-index=\"[^\"]+\" opacity=\"(?<opacity>[^\"]+)\"")
            .Select(match => float.Parse(match.Groups["opacity"].Value, CultureInfo.InvariantCulture))
            .ToArray();
        Assert.Contains(groupOpacities, opacity => opacity < 0.1f);
        XDocument dom = ParseHtml(html.Html);
        XElement attentionVisualization = Assert.Single(ElementsByClass(dom, "pdf-semantic-figure"), figure =>
            figure.Attribute("data-source-page")?.Value == "13");
        Assert.Contains(attentionVisualization.Descendants(), element =>
            element.Name.LocalName == "g" &&
            element.Attribute("data-vector-group-index") != null &&
            element.Attribute("opacity")?.Value == "0" &&
            element.Descendants().Any(path =>
                path.Name.LocalName == "path" &&
                path.Attribute("fill")?.Value == "#D3D3D3"));
        Assert.Contains(attentionVisualization.Descendants(), element =>
            element.Name.LocalName == "g" &&
            element.Attribute("data-vector-group-index") != null &&
            element.Attribute("opacity")?.Value == "0.533" &&
            element.Descendants().Any(path =>
                path.Name.LocalName == "path" &&
                path.Attribute("fill")?.Value == "#E377C2"));
        Assert.Contains(attentionVisualization.Descendants(), element =>
            element.Name.LocalName == "g" &&
            element.Attribute("data-vector-group-index") != null &&
            element.Attribute("clip-path")?.Value.StartsWith("url(#pdf-vector-figure-13-", StringComparison.Ordinal) == true);
        Assert.Contains(attentionVisualization.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Descendants().Any(path =>
                path.Name.LocalName == "path" &&
                path.Attribute("d")?.Value.Contains("M 108 100.787", StringComparison.Ordinal) == true &&
                path.Attribute("d")?.Value.Contains("L 504.005 302.06", StringComparison.Ordinal) == true));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_EmitsSoftPageMarkersInsteadOfFixedPages()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludeLinks = false,
            IncludePaths = false
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(ElementsByClass(dom, "pdf-page"));
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-page"));
        Assert.Contains("pdf-document-continuous", dom.Descendants("body").Single().Attribute("class")?.Value);
        Assert.Contains(".pdf-semantic-page-break", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-continuous-flow .pdf-semantic-page-break::after", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-document-continuous", html.Css, StringComparison.Ordinal);
        Assert.Contains("--pdf-page-gutter: min(24pt, 4vw)", html.Css, StringComparison.Ordinal);
        Assert.Contains(
            "--pdf-page-width: min(612pt, calc(100vw - var(--pdf-page-gutter) - var(--pdf-page-gutter)))",
            html.Css,
            StringComparison.Ordinal);
        Assert.Contains("--pdf-semantic-content-gutter: min(72pt, 10vw)", html.Css, StringComparison.Ordinal);
        Assert.Contains("--pdf-page-corner-shadow: 22pt", html.Css, StringComparison.Ordinal);
        Assert.Contains("background: var(--pdf-page-surround)", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-document-flow > .pdf-semantic-layout-fallback-page:first-child", html.Css, StringComparison.Ordinal);
        Assert.Contains("background: transparent", html.Css, StringComparison.Ordinal);
        Assert.Contains("radial-gradient(ellipse at right top", html.Css, StringComparison.Ordinal);
        Assert.Contains("calc(100% - var(--pdf-page-shadow-mask) - var(--pdf-page-shadow-mask) - var(--pdf-page-corner-shadow) - var(--pdf-page-corner-shadow))", html.Css, StringComparison.Ordinal);
        Assert.Contains("text-align-last: center", html.Css, StringComparison.Ordinal);
        Assert.Contains("break-before: page", html.Css, StringComparison.Ordinal);

        XElement documentFlow = Assert.Single(ElementsByClass(dom, "pdf-semantic-document-flow"));
        XElement verticalHeader = Assert.Single(dom.Descendants("header"), header =>
            header.Value.Contains("arXiv:1706.03762v7", StringComparison.Ordinal));
        Assert.Contains("pdf-semantic-positioned", verticalHeader.Attribute("class")?.Value);
        Assert.Contains("pdf-semantic-vertical", verticalHeader.Attribute("class")?.Value);
        Dictionary<string, string> verticalStyle = ParseStyle(verticalHeader.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePoints(verticalStyle["left"]), 18f, 24f);
        Assert.InRange(ParsePoints(verticalStyle["top"]), 550f, 590f);

        XElement article = Assert.Single(documentFlow.Elements("article"), element =>
            HasClass(element, "pdf-semantic-flow") &&
            HasClass(element, "pdf-semantic-continuous-flow"));
        XElement[] authorBlocks = ElementsByClass(dom, "pdf-semantic-author-block").ToArray();
        Assert.Equal(8, authorBlocks.Length);
        Assert.DoesNotContain(authorBlocks, author =>
            author.Attribute("class")?.Value.Contains("pdf-font-", StringComparison.Ordinal) == true ||
            author.Attribute("class")?.Value.Contains("pdf-color-", StringComparison.Ordinal) == true);
        Assert.Contains(authorBlocks, author => author.Descendants("span").Any(span =>
            span.Attribute("class")?.Value.Contains("pdf-font-", StringComparison.Ordinal) == true));
        XElement[] pageBreaks = ElementsByClass(dom, "pdf-semantic-page-break").ToArray();
        Assert.Equal(layout.Pages.Count, pageBreaks.Length);
        Assert.Equal("page-1", pageBreaks[0].Attribute("id")?.Value);
        Assert.Contains("pdf-semantic-page-start", pageBreaks[0].Attribute("class")?.Value);
        Assert.Equal("1", pageBreaks[0].Attribute("data-page-number")?.Value);
        Assert.Equal("page-2", pageBreaks[1].Attribute("id")?.Value);
        Assert.Equal("2", pageBreaks[1].Attribute("data-page-number")?.Value);

        XElement[] articleContent = article.Descendants().ToArray();
        int pageTwoBreakIndex = Array.IndexOf(articleContent, pageBreaks[1]);
        int introductionIndex = Array.FindIndex(articleContent, element =>
            element.Name.LocalName == "h2" &&
            element.Value == "1 Introduction");
        Assert.True(pageTwoBreakIndex >= 0 && introductionIndex > pageTwoBreakIndex);
        XElement primaryTitle = Assert.Single(
            ElementsByClass(dom, "pdf-semantic-heading"),
            static element => element.Name.LocalName == "h1");
        Assert.Contains("Attention Is All You Need", primaryTitle.Value, StringComparison.Ordinal);

        XElement introductionSection = Assert.Single(article.Descendants("section"), element =>
            element.Attribute("id")?.Value == "section-1-introduction");
        XElement backgroundSection = Assert.Single(article.Descendants("section"), element =>
            element.Attribute("id")?.Value == "section-2-background");
        XElement architectureSection = Assert.Single(article.Descendants("section"), element =>
            element.Attribute("id")?.Value == "section-3-model-architecture");
        Assert.Same(article, introductionSection.Parent);
        Assert.Same(article, backgroundSection.Parent);
        Assert.Same(article, architectureSection.Parent);
        Assert.Equal("heading-1-introduction", introductionSection.Attribute("aria-labelledby")?.Value);
        Assert.Equal("heading-1-introduction", introductionSection.Element("h2")?.Attribute("id")?.Value);
        Assert.Contains(pageBreaks[1].Ancestors(), ancestor => ReferenceEquals(ancestor, introductionSection));
        XElement encoderSection = Assert.Single(architectureSection.Descendants("section"), element =>
            element.Attribute("id")?.Value == "section-3-1-encoder-and-decoder-stacks");
        Assert.Same(architectureSection, encoderSection.Parent);
        Assert.Equal("h3", encoderSection.Elements().First().Name.LocalName);

        XElement abstractHeading = Assert.Single(article.Descendants("h2"), element => element.Value == "Abstract");
        Assert.Contains("pdf-semantic-align-center", abstractHeading.Attribute("class")?.Value);
        Assert.Contains(ElementsByClass(dom, "pdf-semantic-footer"), footer =>
            footer.Value.Contains("31st Conference", StringComparison.Ordinal));
        Assert.Contains(ElementsByClass(dom, "pdf-semantic-footer"), footer => footer.Value == "2");
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesClippedSideBySideCompositeGeometry()
    {
        using PDDocument document = CreateSideBySideImageDocument(includeCaption: true, clipSecondImage: true);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement figure = Assert.Single(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.Equal("222pt", ParseStyle(figure.Attribute("style")?.Value ?? "")["--pdf-semantic-figure-width"]);
        XElement svg = Assert.Single(figure.Descendants(), element => HasClass(element, "pdf-semantic-figure-svg"));
        Assert.Equal("0 0 222 90", svg.Attribute("viewBox")?.Value);
        XElement content = Assert.Single(svg.Elements(), element => element.Name.LocalName == "g");
        Assert.Equal("translate(-72 -282)", content.Attribute("transform")?.Value);
        XElement[] images = content.Elements().Where(static element => element.Name.LocalName == "image").ToArray();
        Assert.Equal(2, images.Length);
        Assert.Equal("72", images[0].Attribute("x")?.Value);
        Assert.Equal("204", images[1].Attribute("x")?.Value);
        Assert.Equal("180", images[1].Attribute("width")?.Value);
        Assert.Equal("120", images[1].Attribute("height")?.Value);
        Assert.Equal("url(#pdf-semantic-image-page-1-clip-1)", images[1].Attribute("clip-path")?.Value);
        XElement clipPath = Assert.Single(svg.Descendants(), element =>
            element.Name.LocalName == "clipPath" &&
            element.Attribute("id")?.Value == "pdf-semantic-image-page-1-clip-1");
        Assert.Contains(clipPath.Descendants(), element =>
            element.Name.LocalName == "path" &&
            element.Attribute("d")?.Value.Contains("204", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsPageBreakInsideContinuingSection()
    {
        using PDDocument document = CreateContinuingSectionDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfSemanticDocument semantic = PdfSemanticExtractor.Extract(layout);
        PdfSemanticElement extractedHeading = Assert.Single(semantic.Elements, element =>
            element.Kind == PdfSemanticElementKind.Heading);
        Assert.Equal(1, extractedHeading.HeadingLevel);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement article = Assert.Single(ElementsByClass(dom, "pdf-semantic-continuous-flow"));
        XElement section = Assert.Single(ElementsByClass(dom, "pdf-semantic-section"));
        XElement heading = Assert.Single(section.Elements("h1"));
        XElement pageTwoBreak = Assert.Single(ElementsByClass(dom, "pdf-semantic-page-break"), element =>
            element.Attribute("data-page-number")?.Value == "2");
        Assert.Same(article, section.Parent);
        Assert.Equal("section-1-continuing-section", section.Attribute("id")?.Value);
        Assert.Equal("heading-1-continuing-section", heading.Attribute("id")?.Value);
        Assert.Contains(pageTwoBreak.Ancestors(), ancestor => ReferenceEquals(ancestor, section));
        Assert.Contains("Second-page content", section.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesCaptionedImageGridGeometry()
    {
        using PDDocument document = CreateGridImageDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement figure = Assert.Single(ElementsByClass(dom, "pdf-semantic-figure"));
        XElement svg = Assert.Single(figure.Descendants(), element => HasClass(element, "pdf-semantic-figure-svg"));
        Assert.Equal("0 0 168 128", svg.Attribute("viewBox")?.Value);
        XElement content = Assert.Single(svg.Elements(), element => element.Name.LocalName == "g");
        Assert.Equal("translate(-150 -252)", content.Attribute("transform")?.Value);
        XElement[] images = content.Elements().Where(static element => element.Name.LocalName == "image").ToArray();
        Assert.Equal(4, images.Length);
        Assert.Equal(["150", "238", "150", "238"], images.Select(image => image.Attribute("x")?.Value));
        Assert.Equal(["252", "252", "320", "320"], images.Select(image => image.Attribute("y")?.Value));
        Assert.All(images, image =>
        {
            Assert.Equal("80", image.Attribute("width")?.Value);
            Assert.Equal("60", image.Attribute("height")?.Value);
        });
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_DoesNotGroupNearbyUncaptionedBodyImages()
    {
        using PDDocument document = CreateSideBySideImageDocument(includeCaption: false, clipSecondImage: false);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement[] figures = ElementsByClass(dom, "pdf-semantic-figure").ToArray();
        Assert.Equal(2, figures.Length);
        Assert.All(figures, figure =>
            Assert.Single(figure.Descendants(), static element => element.Name.LocalName == "image"));
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsSeparatedDensePathClustersAsBoundedFigures()
    {
        PdfLayoutDocument layout = CreateSeparatedDensePathClusterLayoutFixture();

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        }).Html);

        XElement[] figures = ElementsByClass(dom, "pdf-semantic-figure").ToArray();
        Assert.Equal(2, figures.Length);
        Assert.Equal(
            ["0 0 132 40", "0 0 132 40"],
            figures.Select(figure => Assert.Single(
                figure.Elements(),
                element => HasClass(element, "pdf-semantic-figure-svg")).Attribute("viewBox")?.Value));
        Assert.DoesNotContain(figures, figure =>
            ParsePoints(ParseStyle(figure.Attribute("style")?.Value ?? "")["--pdf-semantic-figure-width"]) > 140f);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesFilledBackgroundBehindSemanticText()
    {
        PdfLayoutColor white = new(1f, 1f, 1f, 1f, "DeviceRGB");
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            .. Enumerable.Range(0, 6).Select(index => CreateScientificFixtureLine(
                $"Opening semantic prose line {index + 1:00} establishes ordinary page rhythm.",
                72f,
                50f + index * 14f,
                340f)),
            CreateColoredScientificFixtureLine(
                "Automatic payment is enabled for this invoice.",
                126f,
                150f,
                300f,
                white),
            .. Enumerable.Range(0, 6).Select(index => CreateScientificFixtureLine(
                $"Following semantic prose line {index + 1:00} remains ordinary page content.",
                72f,
                180f + index * 14f,
                340f))
        ],
        [CreateSemanticCalloutPath(new PdfLayoutRectangle(96f, 138f, 400f, 32f))]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);
        XElement notice = Assert.Single(dom.Descendants("p"), static paragraph =>
            paragraph.Value.Contains("Automatic payment", StringComparison.Ordinal));

        Assert.True(HasClass(notice, "pdf-semantic-source-backed"));
        Dictionary<string, string> style = ParseStyle(notice.Attribute("style")?.Value ?? "");
        Assert.Equal(-12f, ParsePoints(style["--pdf-semantic-source-inset-left"]), 2);
        Assert.Equal(400f, ParsePoints(style["--pdf-semantic-source-width"]), 2);
        Assert.Equal("rgba(235,240,245,1)", style["--pdf-semantic-source-background"]);
        Assert.Equal(12f, ParsePoints(style["--pdf-semantic-source-padding-top"]), 2);
        Assert.Equal(70f, ParsePoints(style["--pdf-semantic-source-padding-right"]), 2);
        Assert.Equal(12.5f, ParsePoints(style["--pdf-semantic-source-padding-bottom"]), 2);
        Assert.Equal(30f, ParsePoints(style["--pdf-semantic-source-padding-left"]), 2);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.Matches(
            @"\.pdf-semantic-source-backed\s*\{[^}]*background\s*:",
            converted.Css);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesCompositeFilledBackgroundBehindSemanticText()
    {
        PdfLayoutColor gray = new(0.85f, 0.85f, 0.85f, 1f, "DeviceRGB");
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            .. Enumerable.Range(0, 8).Select(index => CreateScientificFixtureLine(
                $"Opening semantic prose line {index + 1:00} establishes ordinary page rhythm.",
                72f,
                50f + index * 14f,
                340f)),
            CreateSemanticBoldTableRowLine(
                220f,
                ("Telephone - invoice total", 48f, 220f),
                ("201.96", 500f, 60f))
        ],
        [
            CreateFilledRectanglePath(0, new PdfLayoutRectangle(40f, 214f, 264f, 24f), gray),
            CreateFilledRectanglePath(1, new PdfLayoutRectangle(304f, 214f, 264f, 24f), gray)
        ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);
        XElement total = Assert.Single(dom.Descendants("p"), static paragraph =>
            paragraph.Value.Contains("Telephone - invoice total", StringComparison.Ordinal));

        Assert.True(HasClass(total, "pdf-semantic-source-backed"));
        Dictionary<string, string> style = ParseStyle(total.Attribute("style")?.Value ?? "");
        Assert.Equal(528f, ParsePoints(style["--pdf-semantic-source-width"]), 2);
        Assert.Equal("rgba(217,217,217,1)", style["--pdf-semantic-source-background"]);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_GroupsSummaryBesideAuthoredGraphic()
    {
        PdfLayoutRectangle imageBounds = new(324f, 284f, 247f, 250f);
        PdfLayoutImage image = new(
            0,
            "summary-advert",
            PdfLayoutImageKind.XObject,
            imageBounds,
            new PdfLayoutTransform(
                imageBounds.Width,
                0f,
                0f,
                imageBounds.Height,
                imageBounds.X,
                imageBounds.Y),
            247,
            250,
            8,
            "DeviceRGB",
            false,
            "Im0");
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            .. Enumerable.Range(0, 10).Select(index => CreateScientificFixtureLine(
                $"Opening semantic prose line {index + 1:00} establishes ordinary page rhythm.",
                72f,
                60f + index * 14f,
                340f)),
            CreateScientificFixtureLine("Summary", 40f, 288f, 90f, 12f, "Times-Bold"),
            CreateSemanticTableRowLine(314f, ("Telephone", 44f, 120f), ("201.96", 240f, 58f)),
            CreateSemanticTableRowLine(338f, ("VAT", 44f, 120f), ("40.39", 240f, 58f)),
            CreateSemanticBoldTableRowLine(362f, ("Invoice total", 44f, 120f), ("201.96", 240f, 58f)),
            CreateScientificFixtureLine("Following prose resumes below the authored mixed region.", 72f, 570f, 360f)
        ],
        images: [image],
        imageAssets:
        [
            new PdfLayoutImageAsset(
                image.AssetId,
                "assets/images/summary-advert.png",
                "image/png",
                [137, 80, 78, 71])
        ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);
        XElement mixedRegion = Assert.Single(ElementsByClass(dom, "pdf-semantic-flow-mixed-region"));
        XElement text = Assert.Single(mixedRegion.Elements(), element =>
            HasClass(element, "pdf-semantic-flow-mixed-region-text"));
        XElement figure = Assert.Single(mixedRegion.Elements(), element =>
            HasClass(element, "pdf-semantic-flow-mixed-region-figure"));

        Assert.Contains("Summary", text.Value, StringComparison.Ordinal);
        Assert.Single(figure.Descendants(), static element => element.Name.LocalName == "image");
        Assert.Contains("@media (max-width: 700px)", converted.Css, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_KeepsSemanticTextForArtworkFallbackBand()
    {
        PdfLayoutColor white = new(1f, 1f, 1f, 1f, "DeviceRGB");
        PdfLayoutRectangle bandBounds = new(96f, 138f, 400f, 24f);
        PdfLayoutImage fallback = new(
            0,
            "semantic-band-fallback",
            PdfLayoutImageKind.ComplexArtworkFallback,
            bandBounds,
            new PdfLayoutTransform(
                bandBounds.Width,
                0f,
                0f,
                bandBounds.Height,
                bandBounds.X,
                bandBounds.Y),
            400,
            24,
            8,
            "DeviceRGB",
            false,
            "complex-artwork");
        PdfLayoutDocument layout = CreateSemanticHtmlFixture(
        [
            .. Enumerable.Range(0, 6).Select(index => CreateScientificFixtureLine(
                $"Opening semantic prose line {index + 1:00} establishes ordinary page rhythm.",
                72f,
                50f + index * 14f,
                340f)),
            CreateColoredScientificFixtureLine(
                "Account: 4755990301",
                126f,
                146f,
                150f,
                white,
                11f,
                "Times-Bold"),
            .. Enumerable.Range(0, 6).Select(index => CreateScientificFixtureLine(
                $"Following semantic prose line {index + 1:00} remains ordinary page content.",
                72f,
                180f + index * 14f,
                340f))
        ],
        [CreateSemanticCalloutPath(bandBounds)],
        images: [fallback],
        imageAssets:
        [
            new PdfLayoutImageAsset(
                fallback.AssetId,
                "assets/images/semantic-band-fallback.png",
                "image/png",
                [137, 80, 78, 71])
        ]);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(converted.Html);

        XElement figure = Assert.Single(ElementsByClass(dom, "pdf-semantic-figure"));
        Assert.Single(figure.Descendants(), static element => element.Name.LocalName == "image");
        XElement account = Assert.Single(dom.Descendants("p"), static paragraph =>
            paragraph.Value.Contains("Account: 4755990301", StringComparison.Ordinal));
        Assert.True(HasClass(account, "pdf-semantic-visually-hidden"));
        Assert.Matches(
            @"\.pdf-semantic-visually-hidden\s*\{[^}]*clip-path\s*:",
            converted.Css);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_GroupsFullWidthBertArchitectureFigure()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("acl-bert-page-3.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutPage sourcePage = Assert.Single(layout.Pages);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement figure = Assert.Single(ElementsByClass(dom, "pdf-semantic-figure"), element =>
            element.Attribute("data-source-page")?.Value == "1");
        Assert.True(HasClass(figure, "pdf-semantic-column-spanning-figure"));
        Assert.Equal("444.283pt", ParseStyle(figure.Attribute("style")?.Value ?? "")["--pdf-semantic-figure-width"]);

        XElement svg = Assert.Single(figure.Elements(), element => HasClass(element, "pdf-semantic-figure-svg"));
        Assert.Equal("0 0 444.283 178.185", svg.Attribute("viewBox")?.Value);
        XElement content = Assert.Single(svg.Elements(), element => element.Name.LocalName == "g");
        Assert.Equal("translate(-76.859 -64.196)", content.Attribute("transform")?.Value);
        Assert.Equal(sourcePage.Images.Count, svg.Descendants("image").Count());
        Assert.Contains(svg.Descendants("path"), element => element.Attribute("data-path-index") != null);

        XElement preTraining = Assert.Single(svg.Descendants("text"), element => element.Value == "Pre-training");
        XElement fineTuning = Assert.Single(svg.Descendants("text"), element => element.Value == "Fine-Tuning");
        XElement startEndSpan = Assert.Single(svg.Descendants("text"), element => element.Value == "Start/End Span");
        Assert.Equal("139.209", preTraining.Attribute("x")?.Value);
        Assert.Equal("389.17", fineTuning.Attribute("x")?.Value);
        Assert.Equal("240.696", preTraining.Attribute("y")?.Value);
        Assert.Equal(preTraining.Attribute("y")?.Value, fineTuning.Attribute("y")?.Value);
        Assert.Equal("83.761", startEndSpan.Attribute("y")?.Value);
        Assert.Equal("9.226pt", ParseStyle(preTraining.Attribute("style")?.Value ?? "")["font-size"]);
        Assert.Equal("9.226pt", ParseStyle(fineTuning.Attribute("style")?.Value ?? "")["font-size"]);
        Assert.Equal("5.382pt", ParseStyle(startEndSpan.Attribute("style")?.Value ?? "")["font-size"]);

        XElement caption = Assert.Single(figure.Elements("figcaption"));
        Assert.Contains("Figure 1: Overall pre-training and", caption.Value, StringComparison.Ordinal);
        Assert.Contains("all parameters are ﬁne-tuned.", caption.Value, StringComparison.Ordinal);
        Assert.Contains("questions/answers).", caption.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-column-run"), run =>
            run.Value.Contains("Figure 1:", StringComparison.Ordinal) ||
            run.Value == "Pre-training" ||
            run.Value == "Fine-Tuning");

        XElement[] proseColumns = figure.Parent!
            .Elements()
            .Where(element => HasClass(element, "pdf-semantic-column"))
            .ToArray();
        Assert.Equal(2, proseColumns.Length);
        Assert.Contains("2.3 Transfer Learning from Supervised Data", proseColumns[0].Value, StringComparison.Ordinal);
        Assert.Contains("Model Architecture", proseColumns[1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_SemanticContinuousFlow_PreservesFiguresAndCrossPageParagraphContinuations()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeLinks = false
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument dom = ParseHtml(html.Html);

        XElement[] figures = ElementsByClass(dom, "pdf-semantic-figure").ToArray();
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-thematic-break"));
        Assert.Empty(dom.Descendants("hr"));
        Assert.True(figures.Length >= 2);
        Assert.Contains(figures, figure => figure.Attribute("data-source-page")?.Value == "3");
        Assert.Contains(figures, figure => figure.Attribute("data-source-page")?.Value == "4");
        Assert.Contains(figures, figure => figure.Attribute("data-source-page")?.Value == "13");
        Assert.True(ElementsByClass(dom, "pdf-semantic-figure-svg").Count() >= 2);
        XElement[] svgImages = dom.Descendants().Where(static element => element.Name.LocalName == "image").ToArray();
        Assert.Contains(svgImages, image => image.Attribute("href")?.Value == "assets/images/page-4-image-0.png");
        Assert.Contains(svgImages, image => image.Attribute("href")?.Value == "assets/images/page-4-image-1.png");
        XElement attentionVisualization = Assert.Single(figures, figure => figure.Attribute("data-source-page")?.Value == "13");
        XElement[] attentionVisualizationLabels = attentionVisualization.Descendants()
            .Where(static element => element.Name.LocalName == "text" && HasClass(element, "pdf-semantic-figure-text"))
            .ToArray();
        Assert.Contains(attentionVisualizationLabels, label => label.Value == "making");
        Assert.Contains(attentionVisualizationLabels, label => label.Value == "registration");
        Assert.Contains(attentionVisualizationLabels, label =>
            label.Attribute("transform")?.Value.Contains("rotate", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("In A tt p en u", StringComparison.Ordinal));
        XElement figureThreeCaption = Assert.Single(ElementsByClass(dom, "pdf-semantic-caption"), caption =>
            caption.Value.StartsWith("Figure 3:", StringComparison.Ordinal));
        Assert.Equal("figcaption", figureThreeCaption.Name.LocalName);
        Assert.Contains("Best viewed in color.", figureThreeCaption.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("registration registration", figureThreeCaption.Value, StringComparison.Ordinal);
        XElement figureFiveCaption = Assert.Single(ElementsByClass(dom, "pdf-semantic-caption"), caption =>
            caption.Value.StartsWith("Figure 5:", StringComparison.Ordinal));
        Assert.Equal("figcaption", figureFiveCaption.Name.LocalName);
        Assert.Contains("figcaption.pdf-semantic-caption", html.Css, StringComparison.Ordinal);
        Assert.DoesNotContain("Input-Input Layer5", dom.Root?.Value ?? "", StringComparison.Ordinal);
        Assert.Empty(ElementsByClass(dom, "pdf-semantic-figure-space"));
        Assert.Contains(".pdf-semantic-formula", html.Css, StringComparison.Ordinal);
        Assert.Contains(
            ".pdf-semantic-formula.pdf-semantic-formula-native",
            html.Css,
            StringComparison.Ordinal);
        Assert.Contains("max-width: calc(100% - 3em);", html.Css, StringComparison.Ordinal);
        Assert.Contains("overflow-x: auto;", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-formula-run", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-formula-vector-layer", html.Css, StringComparison.Ordinal);
        Assert.DoesNotContain(".pdf-semantic-inline-run", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-inline-fraction", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-math", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-italic", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-formula-radical", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-formula-attached-suffix", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-inline-summation", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-font-cmr10{", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-font-size-9{", html.Css, StringComparison.Ordinal);
        Assert.DoesNotContain(".pdf-font-cmr6{", html.Css, StringComparison.Ordinal);
        Assert.DoesNotContain(".pdf-font-size-7{", html.Css, StringComparison.Ordinal);

        XElement continuedParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-page-spanning"), paragraph =>
            paragraph.Value.StartsWith("An attention function can be described", StringComparison.Ordinal));
        Assert.Equal("p", continuedParagraph.Name.LocalName);
        Assert.Contains("The output is computed as a weighted sum", continuedParagraph.Value, StringComparison.Ordinal);
        Assert.Contains("of the values, where the weight assigned to each value", continuedParagraph.Value, StringComparison.Ordinal);
        Assert.Contains("corresponding key.", continuedParagraph.Value, StringComparison.Ordinal);
        XElement pageFourBreak = Assert.Single(continuedParagraph.Elements(), element =>
            HasClass(element, "pdf-semantic-inline-page-break") &&
            element.Attribute("data-page-number")?.Value == "4");
        XElement pageThreeFooter = Assert.Single(continuedParagraph.Elements(), element =>
            HasClass(element, "pdf-semantic-footer") &&
            element.Value == "3");
        Assert.Contains("pdf-semantic-inline-flow-element", pageThreeFooter.Attribute("class")?.Value);
        Assert.Contains("pdf-semantic-align-center", pageThreeFooter.Attribute("class")?.Value);
        XElement[] continuedParagraphChildren = continuedParagraph.Elements().ToArray();
        Assert.True(
            Array.IndexOf(continuedParagraphChildren, pageThreeFooter) <
            Array.IndexOf(continuedParagraphChildren, pageFourBreak));
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-footer"), footer =>
            footer.Value == "3" &&
            footer.Parent != continuedParagraph);
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            !HasClass(paragraph, "pdf-semantic-page-spanning") &&
            paragraph.Value.StartsWith("of the values, where the weight assigned", StringComparison.Ordinal));

        XElement pageFourFootnote = Assert.Single(ElementsByClass(dom, "pdf-semantic-footnote"), footnote =>
            footnote.Attribute("id")?.Value == "page-4-fn-4");
        Assert.Contains("To illustrate why the dot products get large", pageFourFootnote.Value, StringComparison.Ordinal);
        Assert.Contains("∑", pageFourFootnote.Value, StringComparison.Ordinal);
        Assert.Contains(pageFourFootnote.Descendants("sub"), subscript =>
            subscript.Value == "i" &&
            HasClass(subscript, "pdf-semantic-math"));
        Assert.Contains(pageFourFootnote.Descendants("sub"), subscript =>
            subscript.Value == "k" &&
            HasClass(subscript, "pdf-semantic-math"));
        XElement summation = Assert.Single(pageFourFootnote.Descendants(), element =>
            HasClass(element, "pdf-semantic-inline-summation"));
        Assert.Contains("∑", summation.Value, StringComparison.Ordinal);
        Assert.Contains("i=1", summation.Value, StringComparison.Ordinal);
        Assert.Contains(summation.Descendants("sub"), subscript => subscript.Value == "k");
        Assert.True(
            html.Html.IndexOf("id=\"page-4-fn-4\"", StringComparison.Ordinal) <
            html.Html.IndexOf("id=\"page-5\"", StringComparison.Ordinal));
        Assert.Contains(dom.Descendants("a"), link =>
            link.Attribute("href")?.Value == "#page-4-fn-4" &&
            link.Value == "4");
        XElement pageFourFooter = Assert.Single(ElementsByClass(dom, "pdf-semantic-footer"), footer =>
            footer.Value == "4");
        Assert.Empty(pageFourFooter.Descendants("a"));

        XElement multiHeadIntro = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("Instead of performing a single attention function", StringComparison.Ordinal));
        Assert.DoesNotContain("pdf-semantic-measured-width", multiHeadIntro.Attribute("class")?.Value ?? "");

        XElement formula = Assert.Single(ElementsByClass(dom, "pdf-semantic-formula"), element =>
            element.Attribute("aria-label")?.Value.Contains("MultiHead", StringComparison.Ordinal) == true);
        Assert.Equal("div", formula.Name.LocalName);
        Assert.Equal("math", formula.Attribute("role")?.Value);
        Dictionary<string, string> formulaStyle = ParseStyle(formula.Attribute("style")?.Value ?? "");
        Assert.True(ParsePoints(formulaStyle["--pdf-semantic-formula-width"]) > 150f);
        Assert.True(ParsePoints(formulaStyle["--pdf-semantic-formula-height"]) > 30f);
        XElement[] formulaRuns = formula.Elements().Where(static element =>
            HasClass(element, "pdf-semantic-formula-run")).ToArray();
        Assert.NotEmpty(formulaRuns);
        Assert.Empty(formula.Elements("math"));
        Assert.Contains("MultiHead", string.Concat(formulaRuns.Select(static run => run.Value)), StringComparison.Ordinal);
        Assert.DoesNotContain("Where", string.Concat(formulaRuns.Select(static run => run.Value)), StringComparison.Ordinal);
        Assert.Contains(formulaRuns, run =>
            run.Value == "1" && HasClass(run, "pdf-semantic-formula-attached-suffix"));
        Assert.Contains(formulaRuns, run =>
            run.Value == "i" && HasClass(run, "pdf-semantic-formula-attached-suffix"));
        Assert.DoesNotContain("In this work", formula.Value, StringComparison.Ordinal);
        Assert.Contains(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("Where the projections", StringComparison.Ordinal));

        XElement attentionFormula = Assert.Single(ElementsByClass(dom, "pdf-semantic-formula"), element =>
            element.Attribute("aria-label")?.Value.Contains("Attention(Q, K, V)", StringComparison.Ordinal) == true);
        Assert.Contains(attentionFormula.Descendants(), element =>
            HasClass(element, "pdf-semantic-formula-vector-layer"));
        Assert.Contains(attentionFormula.Descendants(), element =>
            HasClass(element, "pdf-semantic-formula-radical") &&
            element.Value == "√");
        Assert.Contains(attentionFormula.Descendants(), element =>
            element.Name.LocalName == "path");
        Assert.Contains("√", attentionFormula.Value, StringComparison.Ordinal);
        Assert.Contains("dk", attentionFormula.Value, StringComparison.Ordinal);

        XElement attentionCostParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("In this work we employ h = 8", StringComparison.Ordinal));
        Assert.DoesNotContain("pdf-semantic-formula", attentionCostParagraph.Attribute("class")?.Value ?? "");
        Assert.DoesNotContain("pdf-semantic-measured-width", attentionCostParagraph.Attribute("class")?.Value ?? "");
        Assert.Contains("single-head attention with full dimensionality.", attentionCostParagraph.Value, StringComparison.Ordinal);

        XElement sequenceParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("symbol representations", StringComparison.Ordinal) &&
            paragraph.Value.Contains("continuous representations", StringComparison.Ordinal));
        Assert.Contains(sequenceParagraph.Descendants("sub"), subscript =>
            subscript.Value == "1" &&
            HasClass(subscript, "pdf-semantic-math"));
        Assert.Contains(sequenceParagraph.Descendants("sub"), subscript =>
            subscript.Value == "n" &&
            HasClass(subscript, "pdf-semantic-math"));

        XElement selfAttentionComparisonParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("In this section we compare various aspects of self-attention", StringComparison.Ordinal));
        Assert.Contains("such as a hidden layer in a typical sequence transduction encoder", selfAttentionComparisonParagraph.Value, StringComparison.Ordinal);

        XElement encoderParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("The encoder is composed of a stack of N = 6 identical layers.", StringComparison.Ordinal));
        Assert.Contains(encoderParagraph.Descendants(), element =>
            element.Value == "N" &&
            HasClass(element, "pdf-semantic-italic") &&
            HasClass(element, "pdf-semantic-math"));
        Assert.Contains(encoderParagraph.Descendants("sub"), subscript =>
            subscript.Value == "model");

        XElement positionalEncodingParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("relative positions", StringComparison.Ordinal) &&
            paragraph.Value.Contains("linear function", StringComparison.Ordinal));
        Assert.Contains(positionalEncodingParagraph.Descendants("sub"), subscript =>
            subscript.Value == "pos+k");
        Assert.Contains(positionalEncodingParagraph.Descendants("sub"), subscript =>
            subscript.Value == "pos");
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("pos+k can be represented", StringComparison.Ordinal));
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value == "PE pos");

        XElement scaledDotProductParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("We call our particular attention", StringComparison.Ordinal));
        Assert.Contains("and values of dimension", scaledDotProductParagraph.Value, StringComparison.Ordinal);
        Assert.Contains("divide each by √dk", scaledDotProductParagraph.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("a nd values", scaledDotProductParagraph.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("√ nd", scaledDotProductParagraph.Value, StringComparison.Ordinal);
        Assert.Contains(scaledDotProductParagraph.Descendants("sub"), subscript =>
            subscript.Value == "k" &&
            HasClass(subscript, "pdf-semantic-math"));

        XElement scalingParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("we scale the dot products by", StringComparison.Ordinal));
        Assert.Contains("for large values of dk", scalingParagraph.Value, StringComparison.Ordinal);
        XElement[] inverseSquareRootFractions = ElementsByClass(dom, "pdf-semantic-inline-fraction").ToArray();
        Assert.True(inverseSquareRootFractions.Length >= 2);
        Assert.All(inverseSquareRootFractions.Take(2), fraction =>
        {
            Assert.Contains("pdf-semantic-math", fraction.Attribute("class")?.Value);
            Assert.Contains(fraction.Descendants(), element =>
                HasClass(element, "pdf-semantic-inline-fraction-numerator") &&
                element.Value == "1");
            Assert.Contains(fraction.Descendants(), element =>
                HasClass(element, "pdf-semantic-inline-fraction-denominator") &&
                element.Value.Contains("√d", StringComparison.Ordinal));
            Assert.Contains(fraction.Descendants("sub"), subscript =>
                subscript.Value == "k");
        });
        Assert.DoesNotContain("√1", html.Html, StringComparison.Ordinal);

        XElement learningRateFormula = Assert.Single(ElementsByClass(dom, "pdf-semantic-formula"), element =>
            element.Attribute("aria-label")?.Value.Contains("lrate", StringComparison.Ordinal) == true &&
            element.Attribute("aria-label")?.Value.Contains("warmup_steps", StringComparison.Ordinal) == true);
        Assert.Equal("math", learningRateFormula.Attribute("role")?.Value);
        Assert.Contains("(3)", learningRateFormula.Value, StringComparison.Ordinal);
        Assert.Contains("warmup", learningRateFormula.Value, StringComparison.Ordinal);
        Assert.Single(ElementsByClass(dom, "pdf-semantic-formula"), element =>
            element.Attribute("aria-label")?.Value.Contains("lrate", StringComparison.Ordinal) == true);

        XElement regularizationParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("For the base model, we use a rate of", StringComparison.Ordinal));
        Assert.Contains(regularizationParagraph.Descendants(), element =>
            element.Value == "P" &&
            HasClass(element, "pdf-semantic-math"));
        Assert.Contains(regularizationParagraph.Descendants("sub"), subscript =>
            subscript.Value == "drop");

        XElement[] semanticTables = ElementsByClass(dom, "pdf-semantic-table")
            .Where(static element => element.Name.LocalName == "table")
            .ToArray();
        Assert.True(semanticTables.Length >= 2);
        XElement complexityTable = Assert.Single(semanticTables, table =>
            table.Value.Contains("Complexity per Layer", StringComparison.Ordinal) &&
            table.Value.Contains("Self-Attention", StringComparison.Ordinal));
        Assert.Contains(complexityTable.Elements("thead").Descendants("th"), header =>
            header.Value.Contains("Sequential", StringComparison.Ordinal) &&
            header.Value.Contains("Operations", StringComparison.Ordinal));
        XElement selfAttentionComplexity = Assert.Single(complexityTable.Elements("tbody").Descendants("td"), cell =>
            cell.Value.Contains("O(n2", StringComparison.Ordinal));
        Assert.Contains(selfAttentionComplexity.Descendants("sup"), superscript =>
            superscript.Value == "2" &&
            HasClass(superscript, "pdf-semantic-math"));
        Assert.Contains(complexityTable.Descendants("sub"), subscript =>
            subscript.Value == "k" &&
            HasClass(subscript, "pdf-semantic-math"));
        Assert.Contains(complexityTable.Descendants(), cell =>
            HasClass(cell, "pdf-semantic-table-cell-border-bottom") ||
            HasClass(cell, "pdf-semantic-table-cell-border-top"));
        XElement selfAttentionLabel = Assert.Single(complexityTable.Elements("tbody").Descendants("td"), cell =>
            cell.Value == "Self-Attention");
        Assert.Contains("pdf-semantic-table-cell-align-left", selfAttentionLabel.Attribute("class")?.Value);
        Assert.Contains("pdf-semantic-table-cell-align-center", selfAttentionComplexity.Attribute("class")?.Value);
        Assert.Contains(".pdf-semantic-table .pdf-semantic-table-cell-border-top", html.Css, StringComparison.Ordinal);
        Assert.Contains("border-top: 0.45pt solid currentColor", html.Css, StringComparison.Ordinal);
        Assert.Contains(".pdf-semantic-table .pdf-semantic-table-cell-border-bottom", html.Css, StringComparison.Ordinal);
        Assert.DoesNotContain(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.StartsWith("Layer Type", StringComparison.Ordinal));

        XElement bleuTable = Assert.Single(semanticTables, table =>
            table.Value.Contains("Transformer (big)", StringComparison.Ordinal) &&
            table.Value.Contains("28.4", StringComparison.Ordinal));
        XElement[] bleuHeaderRows = bleuTable.Elements("thead").Elements("tr").ToArray();
        Assert.Equal(2, bleuHeaderRows.Length);
        Assert.Equal(new[] { "Model", "BLEU", "Training Cost (FLOPs)" },
            bleuHeaderRows[0].Elements("th").Select(static header => header.Value).ToArray());
        Assert.Equal(new[] { "EN-DE", "EN-FR", "EN-DE", "EN-FR" },
            bleuHeaderRows[1].Elements("th").Select(static header => header.Value).ToArray());
        XElement[] bleuGroupHeaders = bleuHeaderRows[0].Elements("th").ToArray();
        Assert.Equal("2", bleuGroupHeaders[0].Attribute("rowspan")?.Value);
        Assert.Equal("2", bleuGroupHeaders[1].Attribute("colspan")?.Value);
        Assert.Equal("2", bleuGroupHeaders[2].Attribute("colspan")?.Value);
        Assert.All(bleuGroupHeaders, header =>
            Assert.True(HasClass(header, "pdf-semantic-table-cell-border-top")));
        Assert.False(HasClass(bleuGroupHeaders[0], "pdf-semantic-table-cell-border-bottom"));
        Assert.True(HasClass(bleuGroupHeaders[1], "pdf-semantic-table-cell-border-bottom"));
        Assert.True(HasClass(bleuGroupHeaders[2], "pdf-semantic-table-cell-border-bottom"));
        Assert.Contains(bleuTable.Elements("tbody").Descendants("td"), cell =>
            cell.Value == "ByteNet [18]");
        Assert.Contains(bleuTable.Elements("tbody").Descendants("td"), cell =>
            cell.Value == "23.75");
        Assert.Contains(bleuTable.Elements("tbody").Descendants("td"), cell =>
            cell.Value == "Transformer (big)");
        Assert.Contains(bleuTable.Descendants(), cell =>
            HasClass(cell, "pdf-semantic-table-cell-border-bottom"));
        XElement convS2SEnsembleBleu = Assert.Single(bleuTable.Elements("tbody").Descendants("td"), cell =>
            cell.Value == "41.29");
        Assert.True(HasClass(convS2SEnsembleBleu, "pdf-semantic-bold") ||
            convS2SEnsembleBleu.Descendants().Any(value => HasClass(value, "pdf-semantic-bold")));
        XElement transformerBase = Assert.Single(bleuTable.Elements("tbody").Elements("tr"), row =>
            row.Elements("td").First().Value == "Transformer (base model)");
        XElement transformerBaseCost = transformerBase.Elements("td").Last();
        Assert.True(HasClass(transformerBaseCost, "pdf-semantic-bold") ||
            transformerBaseCost.Descendants().Any(value => HasClass(value, "pdf-semantic-bold")));
        XElement transformerBig = Assert.Single(bleuTable.Elements("tbody").Elements("tr"), row =>
            row.Elements("td").First().Value == "Transformer (big)");
        Assert.All(transformerBig.Elements("td"), cell =>
            Assert.True(HasClass(cell, "pdf-semantic-table-cell-border-bottom")));
        Assert.True(HasClass(transformerBig.Elements("td").ElementAt(1), "pdf-semantic-bold") ||
            transformerBig.Elements("td").ElementAt(1).Descendants().Any(value => HasClass(value, "pdf-semantic-bold")));
        Assert.True(HasClass(transformerBig.Elements("td").ElementAt(2), "pdf-semantic-bold") ||
            transformerBig.Elements("td").ElementAt(2).Descendants().Any(value => HasClass(value, "pdf-semantic-bold")));
        Assert.DoesNotContain("border-bottom: 0.35pt solid #d1d5db", html.Css, StringComparison.Ordinal);

        XElement residualDropoutParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("Residual Dropout", StringComparison.Ordinal) &&
            paragraph.Value.Contains("For the base model", StringComparison.Ordinal));
        Assert.Contains(residualDropoutParagraph.Descendants("strong"), strong =>
            strong.Value == "Residual" &&
            HasClass(strong, "pdf-semantic-bold"));
        Assert.Contains(residualDropoutParagraph.Descendants("strong"), strong =>
            strong.Value == "Dropout" &&
            HasClass(strong, "pdf-semantic-bold"));

        XElement labelSmoothingParagraph = Assert.Single(ElementsByClass(dom, "pdf-semantic-paragraph"), paragraph =>
            paragraph.Value.Contains("Label Smoothing", StringComparison.Ordinal) &&
            paragraph.Value.Contains("label smoothing of value", StringComparison.Ordinal));
        Assert.Contains(labelSmoothingParagraph.Descendants("strong"), strong =>
            strong.Value == "Label" &&
            HasClass(strong, "pdf-semantic-bold"));
        Assert.Contains(labelSmoothingParagraph.Descendants("strong"), strong =>
            strong.Value == "Smoothing" &&
            HasClass(strong, "pdf-semantic-bold"));

        XElement variationTable = Assert.Single(semanticTables, table =>
            table.Value.Contains("Pdrop", StringComparison.Ordinal) &&
            table.Value.Contains("base", StringComparison.Ordinal) &&
            table.Value.Contains("big", StringComparison.Ordinal));
        XElement[] variationHeaderRows = variationTable.Elements("thead").Elements("tr").ToArray();
        Assert.Equal(2, variationHeaderRows.Length);
        Assert.Contains(variationHeaderRows[0].Elements("th"), header => header.Value == "train");
        Assert.Contains(variationHeaderRows[1].Elements("th"), header => header.Value == "steps");
        Assert.Contains(variationHeaderRows[0].Elements("th"), header => header.Value == "params");
        XElement parameterScaleHeader = Assert.Single(variationHeaderRows[1].Elements("th"), header =>
            header.Value.Contains("×106", StringComparison.Ordinal));
        Assert.Contains("×106", parameterScaleHeader.Value, StringComparison.Ordinal);
        Assert.Contains(parameterScaleHeader.Descendants("sup"), superscript => superscript.Value == "6");
        Assert.Contains(variationTable.Elements("tbody").Elements("tr"), row =>
            row.Elements("td").First().Value == "big" &&
            row.Elements("td").Last().Value == "213");
        Assert.Contains(variationTable.Descendants(), cell =>
            HasClass(cell, "pdf-semantic-table-cell-border-right"));

        XElement parserTable = Assert.Single(semanticTables, table =>
            table.Value.Contains("Parser", StringComparison.Ordinal) &&
            table.Value.Contains("WSJ 23 F1", StringComparison.Ordinal));
        Assert.Contains("pdf-semantic-measured-width", parserTable.Attribute("class")?.Value);
        Assert.DoesNotContain("pdf-semantic-table-centered-cells", parserTable.Attribute("class")?.Value ?? "");
        Dictionary<string, string> parserTableStyle = ParseStyle(parserTable.Attribute("style")?.Value ?? "");
        Assert.InRange(ParsePercent(parserTableStyle["--pdf-semantic-width"]), 80f, 97f);
        Assert.Equal("center", parserTableStyle["--pdf-semantic-align-self"]);
        XElement parserHeaderRow = Assert.Single(parserTable.Elements("thead").Elements("tr"));
        Assert.Equal(new[] { "Parser", "Training", "WSJ 23 F1" },
            parserHeaderRow.Elements("th").Select(static header => header.Value).ToArray());
        Assert.Contains(parserTable.Elements("tbody").Elements("tr"), row =>
            row.Elements("td").First().Value.StartsWith("Vinyals & Kaiser", StringComparison.Ordinal) &&
            row.Elements("td").Last().Value == "88.3");
        Assert.Contains(parserTable.Descendants(), cell =>
            HasClass(cell, "pdf-semantic-table-cell-border-right"));
        Assert.Contains(parserTable.Descendants(), cell =>
            HasClass(cell, "pdf-semantic-table-cell-align-center"));
    }

    [Fact]
    public async Task Convert_SemanticContinuousFlow_RendersReadableFlowInBrowser()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImages = false,
            IncludeLinks = false,
            IncludePaths = false
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1400
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        ContinuousFlowMetrics metrics = await page.EvaluateAsync<ContinuousFlowMetrics>(
            """
            () => {
              const documentFlow = document.querySelector(".pdf-semantic-document-flow");
              const flow = document.querySelector(".pdf-semantic-continuous-flow");
              const markers = Array.from(document.querySelectorAll(".pdf-semantic-page-break"));
              const introduction = Array.from(document.querySelectorAll("h2"))
                .find(element => element.textContent === "1 Introduction");
              const pageThreeFooter = Array.from(document.querySelectorAll(".pdf-semantic-page-spanning > .pdf-semantic-footer"))
                .find(element => element.textContent.trim() === "3");
              const pageSixFooter = Array.from(document.querySelectorAll(".pdf-semantic-page-spanning > .pdf-semantic-footer"))
                .find(element => element.textContent.trim() === "6");
              const pageFourMarker = document.querySelector("#page-4");
              const documentBox = documentFlow.getBoundingClientRect();
              const flowBox = flow.getBoundingClientRect();
              const flowCenter = flowBox.left + flowBox.width / 2;
              const textCenterOffset = element => {
                const range = document.createRange();
                range.selectNodeContents(element);
                const textBox = range.getBoundingClientRect();
                range.detach();
                return Math.abs((textBox.left + textBox.width / 2) - flowCenter);
              };
              const childRightOverflow = Math.max(0, ...Array.from(flow.children)
                .filter(child => !child.classList.contains("pdf-semantic-page-break"))
                .map(child => child.getBoundingClientRect().right - documentBox.right));

              return {
                fixedPageCount: document.querySelectorAll(".pdf-page").length,
                markerCount: markers.length,
                documentWidth: documentBox.width,
                flowWidth: flowBox.width,
                firstMarkerTop: markers[0].getBoundingClientRect().top,
                secondMarkerTop: markers[1].getBoundingClientRect().top,
                introductionTop: introduction.getBoundingClientRect().top,
                pageThreeFooterBottom: pageThreeFooter.getBoundingClientRect().bottom,
                pageFourMarkerTop: pageFourMarker.getBoundingClientRect().top,
                pageThreeFooterCenterOffset: textCenterOffset(pageThreeFooter),
                pageSixFooterCenterOffset: textCenterOffset(pageSixFooter),
                childRightOverflow
              };
            }
            """);

        Assert.Equal(0, metrics.FixedPageCount);
        Assert.Equal(layout.Pages.Count, metrics.MarkerCount);
        Assert.InRange(metrics.DocumentWidth, 780, 840);
        Assert.InRange(metrics.FlowWidth, 500, 540);
        Assert.True(metrics.SecondMarkerTop > metrics.FirstMarkerTop);
        Assert.True(metrics.IntroductionTop > metrics.SecondMarkerTop);
        Assert.True(
            metrics.PageThreeFooterBottom <= metrics.PageFourMarkerTop + 1.0,
            $"Page 3 footer renders below the page 4 marker by {metrics.PageThreeFooterBottom - metrics.PageFourMarkerTop:0.###} CSS pixels.");
        Assert.True(
            metrics.PageThreeFooterCenterOffset <= 1.0,
            $"Page 3 footer text is {metrics.PageThreeFooterCenterOffset:0.###} CSS pixels away from center.");
        Assert.True(
            metrics.PageSixFooterCenterOffset <= 1.0,
            $"Page 6 footer text is {metrics.PageSixFooterCenterOffset:0.###} CSS pixels away from center.");
        Assert.True(
            metrics.ChildRightOverflow <= 1.0,
            $"Continuous semantic flow extends {metrics.ChildRightOverflow:0.###} CSS pixels outside the document column.");

        await page.SetViewportSizeAsync(390, 1400);
        double[] narrowGeometry = await page.EvaluateAsync<double[]>(
            """
            () => {
              const documentBox = document.querySelector(".pdf-semantic-document-flow").getBoundingClientRect();
              const flowBox = document.querySelector(".pdf-semantic-continuous-flow").getBoundingClientRect();
              return [
                documentBox.left / window.innerWidth,
                documentBox.width / window.innerWidth,
                flowBox.left / window.innerWidth,
                flowBox.width / window.innerWidth
              ];
            }
            """);

        Assert.InRange(narrowGeometry[0], 0.039, 0.041);
        Assert.InRange(narrowGeometry[1], 0.919, 0.921);
        Assert.InRange(narrowGeometry[2], 0.139, 0.141);
        Assert.InRange(narrowGeometry[3], 0.719, 0.721);
    }

    [Fact]
    public async Task Convert_SemanticTextMode_DoesNotClipArxivPageFlow()
    {
        using PDDocument document = Loader.LoadPDF(Path.Combine(AppContext.BaseDirectory, "Fixtures", "arxiv-sample.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            IncludeLinks = false
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic
        });

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1200,
                Height = 1400
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        string[] captionAlignments = await page.EvaluateAsync<string[]>(
            """
            () => Array.from(document.querySelectorAll("caption.pdf-semantic-table-caption"))
              .filter(caption => /^Table [1-4]:/.test(caption.textContent.trim()))
              .map(caption => {
                const label = caption.textContent.trim().match(/^Table \d+:/)[0];
                const sourcePage = caption.closest(".pdf-semantic-page").dataset.pageNumber;
                const content = caption.querySelector(".pdf-semantic-table-caption-content");
                return `${label}|page-${sourcePage}|${getComputedStyle(caption).textAlign}|${getComputedStyle(content).textAlign}`;
              })
            """);
        Assert.Equal(
            [
                "Table 1:|page-6|left|left",
                "Table 2:|page-8|left|left",
                "Table 3:|page-9|left|left",
                "Table 4:|page-10|left|left"
            ],
            captionAlignments);

        double[] overflows = await page.EvaluateAsync<double[]>(
            """
            () => Array.from(document.querySelectorAll(".pdf-semantic-page"))
              .slice(0, 7)
              .map(page => {
                const flow = page.querySelector(".pdf-semantic-flow");
                if (!flow) {
                  return 0;
                }

                const pageBottom = page.getBoundingClientRect().bottom;
                const children = Array.from(flow.children);
                return Math.max(0, ...children.map(child => child.getBoundingClientRect().bottom - pageBottom));
              })
            """);

        string[] overflowDetails = await page.EvaluateAsync<string[]>(
            """
            () => Array.from(document.querySelectorAll(".pdf-semantic-page"))
              .slice(0, 7)
              .map((page, index) => {
                const flow = page.querySelector(".pdf-semantic-flow");
                if (!flow) {
                  return `page ${index + 1}: no semantic flow`;
                }

                const pageBottom = page.getBoundingClientRect().bottom;
                const child = Array.from(flow.children)
                  .map(child => ({ child, box: child.getBoundingClientRect() }))
                  .sort((left, right) => right.box.bottom - left.box.bottom)[0];
                if (!child) {
                  return `page ${index + 1}: no flow children`;
                }

                const classes = child.child.getAttribute("class") || child.child.tagName.toLowerCase();
                const text = (child.child.textContent || "").trim().replace(/\s+/g, " ").slice(0, 120);
                return `page ${index + 1}: ${classes}; bottom=${child.box.bottom.toFixed(3)}; pageBottom=${pageBottom.toFixed(3)}; text=${text}`;
              })
            """);

        Assert.True(overflows.Length >= 7);
        Assert.Equal(overflows.Length, overflowDetails.Length);
        for (int index = 0; index < overflows.Length; index++)
        {
            Assert.True(
                overflows[index] <= 1.0,
                $"Semantic flow on page {index + 1} extends {overflows[index]:0.###} CSS pixels below the page. {overflowDetails[index]}");
        }
    }

    [Fact]
    public void Convert_ForegroundBoxMaskMatchesLayoutRuns()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (Box mask) Tj
            0 -24 Td
            (Second) Tj
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        PdfLayoutRectangle[] expected = layout.Pages[0].Runs.Select(run => run.Bounds).ToArray();
        PdfLayoutRectangle[] actual = ElementsByClass(dom, "pdf-text-run")
            .Select(span => RectangleFromStyle(ParseStyle(span.Attribute("style")?.Value ?? "")))
            .ToArray();

        Assert.Equal(expected.Length, actual.Length);
        Assert.True(ForegroundIntersectionOverUnion(expected, actual) >= 0.995);
    }

    [Fact]
    public void Convert_4ppHighlightingFixtureUsesFittedTextForCompressedGlyphBoxes()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("4PP-Highlighting.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement[] fittedRuns = ElementsByClass(dom, "pdf-text-run-svg").ToArray();
        XElement[] textRuns = ElementsByClass(dom, "pdf-text-run").ToArray();

        Assert.NotEmpty(fittedRuns);
        Assert.Equal(layout.Pages[0].Runs.Count, textRuns.Length);
        Assert.True(TextCoverage(layout.Text, dom.Root?.Value ?? "") >= 0.99);
        foreach (XElement textRun in textRuns.Take(8))
        {
            Dictionary<string, string> style = ParseStyle(textRun.Attribute("style")?.Value ?? "");
            Assert.True(ParsePoints(style["font-size"]) < 6);
        }
    }

    [Fact]
    public void Convert_UsesMeasuredSvgTextForUnknownBrowserFontMetrics()
    {
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceRGB");
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutRectangle textBounds = new(72f, 80f, 180f, 16f);
        PdfTextGlyph glyph = new("Custom display title", "SubsetDisplayFont", 20f, 0f, textBounds, black);
        PdfTextRun run = new("Custom display title", "SubsetDisplayFont", 20f, 0f, textBounds, black, [glyph]);
        PdfTextLine line = new(run.Text, textBounds, [run]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [glyph],
            [run],
            [line],
            [new PdfTextBlock(run.Text, textBounds, [line])],
            [],
            [],
            [],
            [],
            [],
            []);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));
        XDocument dom = ParseHtml(html.Html);

        XElement fittedRun = Assert.Single(ElementsByClass(dom, "pdf-text-run"));
        XElement fittedText = Assert.Single(fittedRun.Descendants(), element => HasClass(element, "pdf-text-run-svg"))
            .Descendants()
            .Single(element => element.Name.LocalName == "text");
        Assert.Equal("180", fittedText.Attribute("textLength")?.Value);
        Assert.Equal("spacingAndGlyphs", fittedText.Attribute("lengthAdjust")?.Value);
        Dictionary<string, string> style = ParseStyle(fittedRun.Attribute("style")?.Value ?? "");
        Assert.Equal(20f, ParsePoints(style["font-size"]));
    }

    [Fact]
    public void Convert_UsesPdfRunWidthForExportedBrowserFont()
    {
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceRGB");
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutRectangle leadingBounds = new(12f, 80f, 60f, 12f);
        PdfLayoutRectangle textBounds = new(72f, 80f, 140f, 12f);
        PdfLayoutRectangle followingBounds = new(212f, 80f, 50f, 12f);
        PdfTextGlyph leadingGlyph = new("Leading ", "SubsetEmbedded-Regular", 12f, 0f, leadingBounds, black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextGlyph glyph = new("Embedded bold segment", "SubsetEmbedded-Bold", 12f, 0f, textBounds, black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextGlyph followingGlyph = new(" trailing", "SubsetEmbedded-Regular", 12f, 0f, followingBounds, black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextRun leadingRun = new(leadingGlyph.Text, leadingGlyph.FontName, leadingGlyph.FontSize, 0f, leadingBounds, black, [leadingGlyph]);
        PdfTextRun run = new(glyph.Text, glyph.FontName, glyph.FontSize, 0f, textBounds, black, [glyph]);
        PdfTextRun followingRun = new(followingGlyph.Text, followingGlyph.FontName, followingGlyph.FontSize, 0f, followingBounds, black, [followingGlyph]);
        PdfLayoutRectangle lineBounds = new(12f, 80f, 250f, 12f);
        PdfTextLine line = new(leadingRun.Text + run.Text + followingRun.Text, lineBounds, [leadingRun, run, followingRun]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [leadingGlyph, glyph, followingGlyph],
            [leadingRun, run, followingRun],
            [line],
            [new PdfTextBlock(run.Text, textBounds, [line])],
            [],
            [],
            [],
            [],
            [],
            []);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(new PdfLayoutDocument([page], [])).Html);

        XElement fittedRun = Assert.Single(
            ElementsByClass(dom, "pdf-text-run"),
            element => element.Attribute("data-font")?.Value == "SubsetEmbedded-Bold");
        XElement fittedText = Assert.Single(fittedRun.Descendants(), element => HasClass(element, "pdf-text-run-svg"))
            .Descendants()
            .Single(element => element.Name.LocalName == "text");
        Assert.Equal("140", fittedText.Attribute("textLength")?.Value);
        Assert.Equal("spacingAndGlyphs", fittedText.Attribute("lengthAdjust")?.Value);
        Assert.Contains("font-weight:700", fittedText.Attribute("style")?.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_FittedEmbeddedFontRunsUseFontSizedViewportWithPdfBaseline()
    {
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceRGB");
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutRectangle normalBounds = new(72f, 80f, 150f, 7.56f);
        PdfLayoutRectangle fragmentBounds = new(222f, 81.56f, 180f, 6f);
        PdfTextGlyph normalGlyph = new(
            "The embedded browser font ",
            "AAAAAA+SourceSansPro-Regular",
            12f,
            0f,
            normalBounds,
            black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextGlyph fragmentGlyph = new(
            "Workgroup’s objective",
            "BBBBBB+SourceSansPro-Regular",
            12f,
            0f,
            fragmentBounds,
            black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextRun normalRun = new(
            normalGlyph.Text,
            normalGlyph.FontName,
            normalGlyph.FontSize,
            0f,
            normalBounds,
            black,
            [normalGlyph]);
        PdfTextRun fragmentRun = new(
            fragmentGlyph.Text,
            fragmentGlyph.FontName,
            fragmentGlyph.FontSize,
            0f,
            fragmentBounds,
            black,
            [fragmentGlyph]);
        PdfLayoutRectangle lineBounds = new(72f, 80f, 330f, 7.56f);
        PdfTextLine line = new(normalRun.Text + fragmentRun.Text, lineBounds, [normalRun, fragmentRun]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [normalGlyph, fragmentGlyph],
            [normalRun, fragmentRun],
            [line],
            [new PdfTextBlock(line.Text, lineBounds, [line])],
            [],
            [],
            [],
            [],
            [],
            []);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(new PdfLayoutDocument([page], [])).Html);

        XElement[] fittedRuns = ElementsByClass(dom, "pdf-text-run").ToArray();
        Assert.Equal(2, fittedRuns.Length);
        foreach (XElement fittedRun in fittedRuns)
        {
            Dictionary<string, string> runStyle = ParseStyle(fittedRun.Attribute("style")?.Value ?? "");
            XElement svg = Assert.Single(fittedRun.Descendants(), element => HasClass(element, "pdf-text-run-svg"));
            Dictionary<string, string> svgStyle = ParseStyle(svg.Attribute("style")?.Value ?? "");
            XElement text = Assert.Single(svg.Descendants(), element => element.Name.LocalName == "text");
            string[] viewBox = svg.Attribute("viewBox")!.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            Assert.Equal(12f, ParsePoints(runStyle["font-size"]));
            Assert.Equal(12f, float.Parse(viewBox[3], CultureInfo.InvariantCulture));
            Assert.Equal(12f, ParsePoints(svgStyle["height"]));
            Assert.Equal(ParsePoints(runStyle["width"]), float.Parse(text.Attribute("textLength")!.Value, CultureInfo.InvariantCulture));
            Assert.Contains("font-size:12px", text.Attribute("style")?.Value, StringComparison.Ordinal);

            float runTop = ParsePoints(runStyle["top"]);
            float runHeight = ParsePoints(runStyle["height"]);
            float svgTop = ParsePoints(svgStyle["top"]);
            float textBaseline = float.Parse(text.Attribute("y")!.Value, CultureInfo.InvariantCulture);
            Assert.Equal(runTop + runHeight, runTop + svgTop + textBaseline, 3);
        }

        XElement normalFittedRun = fittedRuns.Single(run => run.Value.Contains("The embedded browser font", StringComparison.Ordinal));
        XElement fragmentFittedRun = fittedRuns.Single(run => run.Value.Contains("Workgroup’s objective", StringComparison.Ordinal));
        Dictionary<string, string> fragmentStyle = ParseStyle(fragmentFittedRun.Attribute("style")?.Value ?? "");
        Assert.Equal(6f, ParsePoints(fragmentStyle["height"]));
        XElement normalSvg = Assert.Single(normalFittedRun.Descendants(), element => HasClass(element, "pdf-text-run-svg"));
        XElement fragmentSvg = Assert.Single(fragmentFittedRun.Descendants(), element => HasClass(element, "pdf-text-run-svg"));
        Assert.Equal(7.56f, float.Parse(
            Assert.Single(normalSvg.Descendants(), element => element.Name.LocalName == "text").Attribute("y")!.Value,
            CultureInfo.InvariantCulture));
        Assert.Equal(7.56f, float.Parse(
            Assert.Single(fragmentSvg.Descendants(), element => element.Name.LocalName == "text").Attribute("y")!.Value,
            CultureInfo.InvariantCulture));
        Assert.Equal(0f, ParsePoints(ParseStyle(normalSvg.Attribute("style")!.Value)["top"]));
        Assert.Equal(-1.56f, ParsePoints(ParseStyle(fragmentSvg.Attribute("style")!.Value)["top"]));
    }

    [Fact]
    public void Convert_UsesPdfRunWidthBesideCompressedPunctuation()
    {
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceRGB");
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutRectangle textBounds = new(72f, 80f, 100f, 8f);
        PdfLayoutRectangle dashBounds = new(172f, 83f, 5f, 5f);
        PdfTextGlyph textGlyph = new("Text before dash", "SubsetEmbedded-Regular", 10f, 0f, textBounds, black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextGlyph dashGlyph = new("–", "SubsetEmbedded-Regular", 10f, 0f, dashBounds, black)
        {
            UsesBrowserFontAsset = true
        };
        PdfTextRun textRun = new(textGlyph.Text, textGlyph.FontName, textGlyph.FontSize, 0f, textBounds, black, [textGlyph]);
        PdfTextRun dashRun = new(dashGlyph.Text, dashGlyph.FontName, dashGlyph.FontSize, 0f, dashBounds, black, [dashGlyph]);
        PdfLayoutRectangle lineBounds = new(72f, 80f, 105f, 8f);
        PdfTextLine line = new(textRun.Text + dashRun.Text, lineBounds, [textRun, dashRun]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [textGlyph, dashGlyph],
            [textRun, dashRun],
            [line],
            [new PdfTextBlock(line.Text, lineBounds, [line])],
            [],
            [],
            [],
            [],
            [],
            []);

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(new PdfLayoutDocument([page], [])).Html);

        XElement[] fittedRuns = ElementsByClass(dom, "pdf-text-run-svg").ToArray();
        Assert.Equal(2, fittedRuns.Length);
        Assert.Contains(fittedRuns, svg => svg.Descendants().Any(text => text.Value == "Text before dash"));
        Assert.Contains(fittedRuns, svg => svg.Descendants().Any(text => text.Value == "–"));
    }

    [Fact]
    public void Convert_AxialShading_EmitsAnSvgGradientLayer()
    {
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutShading shading = new(
            0,
            2,
            new PdfLayoutRectangle(72f, 300f, 240f, 80f),
            72f,
            340f,
            0f,
            312f,
            340f,
            0f,
            [
                new PdfLayoutGradientStop(0f, new PdfLayoutColor(1f, 0f, 0f, 1f, "DeviceRGB")),
                new PdfLayoutGradientStop(1f, new PdfLayoutColor(0f, 0f, 1f, 1f, "DeviceRGB"))
            ]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [],
            [],
            [shading],
            [],
            [],
            []);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));
        XDocument dom = ParseHtml(html.Html);

        XElement shadingLayer = Assert.Single(ElementsByClass(dom, "pdf-shading-layer"));
        XElement gradient = Assert.Single(shadingLayer.Descendants(), element => element.Name.LocalName == "linearGradient");
        Assert.Equal("72", gradient.Attribute("x1")?.Value);
        Assert.Equal("312", gradient.Attribute("x2")?.Value);
        Assert.Equal(2, gradient.Descendants().Count(element => element.Name.LocalName == "stop"));
        XElement rectangle = Assert.Single(ElementsByClass(dom, "pdf-shading"));
        Assert.Equal("80", rectangle.Attribute("height")?.Value);
    }

    [Fact]
    public void Convert_TensorPatchShading_EmitsAClippedSvgMesh()
    {
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutShading shading = new(
            0,
            7,
            new PdfLayoutRectangle(72f, 300f, 80f, 80f),
            0f,
            0f,
            0f,
            0f,
            0f,
            0f,
            [],
            [
                new PdfLayoutShadingTriangle(
                    72f,
                    300f,
                    152f,
                    300f,
                    72f,
                    380f,
                    new PdfLayoutColor(1f, 0f, 0f, 1f, "DeviceRGB"))
            ]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [],
            [],
            [shading],
            [],
            [],
            []);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));
        XDocument dom = ParseHtml(html.Html);

        XElement mesh = Assert.Single(ElementsByClass(dom, "pdf-tensor-shading"));
        Assert.Contains("-clip", mesh.Attribute("clip-path")?.Value);
        XElement triangle = Assert.Single(mesh.Elements(), element => element.Name.LocalName == "path");
        Assert.Equal("#FF0000", triangle.Attribute("fill")?.Value);
        Assert.DoesNotContain(
            mesh.Descendants(),
            element => element.Name.LocalName.EndsWith("Gradient", StringComparison.Ordinal));
    }

    [Fact]
    public void Convert_OpaqueShapeAlphaPath_EmitsSvgPath()
    {
        PdfLayoutPath path = CreateShapeAlphaPath(alpha: 1f);
        PdfLayoutPage page = CreatePathPage(path);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));

        Assert.Contains("data-path-index=\"0\"", html.Html, StringComparison.Ordinal);
        Assert.Contains("pdf-vector-layer", html.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_TranslucentShapeAlphaPath_DoesNotEmitAnIncorrectSvgOpacityArtifact()
    {
        PdfLayoutPath path = CreateShapeAlphaPath(alpha: 0.75f);
        PdfLayoutPage page = CreatePathPage(path);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));

        Assert.DoesNotContain("data-path-index=\"0\"", html.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("pdf-vector-layer", html.Html, StringComparison.Ordinal);
    }

    private static PdfLayoutPath CreateShapeAlphaPath(float alpha)
    {
        return new PdfLayoutPath(
            0,
            [
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, 72f, 80f, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 192f, 80f, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 192f, 104f, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
            ],
            new PdfLayoutRectangle(72f, 80f, 120f, 24f),
            new PdfLayoutColor(0f, 0f, 0f, alpha, "DeviceCMYK"),
            null,
            1,
            usesShapeAlpha: true);
    }

    private static PdfLayoutPage CreatePathPage(PdfLayoutPath path)
    {
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        return new PdfLayoutPage(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [],
            [path],
            [],
            [],
            [],
            []);
    }

    [Fact]
    public void Convert_FixedTextPreservesFontPresentationAndCorrectsAdjacentTransformedRuns()
    {
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceRGB");
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfTextRun bold = CreateRun("Bold text", "ABCDEF+SourceSansPro-Bold", 10f, new PdfLayoutRectangle(72f, 80f, 42f, 7f), black);
        PdfTextRun italic = CreateRun("Italic text", "ABCDEF+SourceSansPro-Italic", 10f, new PdfLayoutRectangle(72f, 100f, 44f, 7f), black);
        PdfTextRun transformed = CreateRun("Transformed text fragment", "ABCDEF+SourceSansPro-Regular", 6.563f, new PdfLayoutRectangle(72f, 121.17f, 122.168f, 5.25f), black);
        PdfTextRun adjacent = CreateRun(" continues on the same baseline", "ABCDEF+SourceSansPro-Regular", 10f, new PdfLayoutRectangle(194.33f, 119.805f, 180f, 6.615f), black);
        PdfTextRun[] runs = [bold, italic, transformed, adjacent];
        PdfTextLine[] lines = runs
            .Select(run => new PdfTextLine(run.Text, run.Bounds, [run]))
            .ToArray();
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            runs.SelectMany(run => run.Glyphs).ToArray(),
            runs,
            lines,
            [new PdfTextBlock(string.Join(" ", runs.Select(run => run.Text)), new PdfLayoutRectangle(72f, 80f, 302.33f, 46.42f), lines)],
            [],
            [],
            [],
            [],
            [],
            []);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));
        XDocument dom = ParseHtml(html.Html);

        XElement boldElement = Assert.Single(ElementsByClass(dom, "pdf-text-run"), element =>
            element.Attribute("data-font")?.Value.Contains("Bold", StringComparison.Ordinal) == true);
        XElement italicElement = Assert.Single(ElementsByClass(dom, "pdf-text-run"), element =>
            element.Attribute("data-font")?.Value.Contains("Italic", StringComparison.Ordinal) == true);
        Dictionary<string, string> boldStyle = ParseStyle(boldElement.Attribute("style")?.Value ?? "");
        Dictionary<string, string> italicStyle = ParseStyle(italicElement.Attribute("style")?.Value ?? "");
        Assert.Equal("700", boldStyle["font-weight"]);
        Assert.Equal("italic", italicStyle["font-style"]);

        XElement boldSvgText = Assert.Single(boldElement.Descendants(), element => element.Name.LocalName == "text");
        Dictionary<string, string> boldSvgStyle = ParseStyle(boldSvgText.Attribute("style")?.Value ?? "");
        Assert.Equal("700", boldSvgStyle["font-weight"]);

        XElement transformedElement = Assert.Single(ElementsByClass(dom, "pdf-text-run"), element =>
            element.Value.Contains("Transformed text fragment", StringComparison.Ordinal));
        Dictionary<string, string> transformedStyle = ParseStyle(transformedElement.Attribute("style")?.Value ?? "");
        Assert.Equal(10f, ParsePoints(transformedStyle["font-size"]));
    }

    [Fact]
    public void Convert_PublicAcroFormFixturePreservesWidgetAppearancesBehindControls()
    {
        using PDDocument document = Loader.LoadPDF(FixturePath("Acroform-PDFBOX-2333.pdf"));
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfLayoutImage[] appearanceImages = layout.Pages[0].Images
            .Where(image => image.Kind == PdfLayoutImageKind.AnnotationAppearance)
            .ToArray();
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement[] imageElements = ElementsByClass(dom, "pdf-image")
            .Where(element => (element.Attribute("data-asset-id")?.Value ?? string.Empty).Contains("-annotation-", StringComparison.Ordinal))
            .ToArray();

        Assert.True(appearanceImages.Length >= 10);
        Assert.NotEmpty(layout.Pages[0].FormControls);
        Assert.Equal(appearanceImages.Length, imageElements.Length);
        Assert.Equal(layout.Pages[0].FormControls.Count, ElementsByClass(dom, "pdf-form-control").Count());
        Assert.Equal(appearanceImages.Length, html.Assets.Count(asset => asset.ContentType == "image/png"));
        Assert.All(appearanceImages, image =>
        {
            Assert.True(image.Bounds.Width > 0);
            Assert.True(image.Bounds.Height > 0);
            Assert.True(image.IntrinsicWidth > 0);
            Assert.True(image.IntrinsicHeight > 0);
        });
    }

    [Fact]
    public void Convert_EmitsNativeFormGroupsAndStableLabelAssociations()
    {
        PdfLayoutRectangle pageBounds = new(0, 0, 612, 792);
        PdfLayoutFormControl[] controls =
        [
            new(0, "fullName", "Full name", PdfLayoutFormControlKind.Text, new(20, 40, 180, 24),
                sourceLabelText: "Full legal name"),
            new(1, "tax.c1_1[0]", "Individual", PdfLayoutFormControlKind.CheckBox, new(20, 80, 16, 16),
                options: [new("individual", "Individual")], sourceLabelText: "Individual",
                authoredHierarchyKey: "tax", groupKey: "tax.c1_1", groupKind: PdfLayoutFormGroupKind.CheckBox,
                groupLabelText: "Tax classification"),
            new(2, "tax.c1_2[0]", "Consent", PdfLayoutFormControlKind.CheckBox, new(20, 225, 16, 16),
                options: [new("yes", "Yes")], sourceLabelText: "Unrelated consent", authoredHierarchyKey: "tax"),
            new(3, "tax.c1_1[1]", "Corporation", PdfLayoutFormControlKind.CheckBox, new(20, 105, 16, 16),
                options: [new("corporation", "Corporation")], sourceLabelText: "Corporation",
                authoredHierarchyKey: "tax", groupKey: "tax.c1_1", groupKind: PdfLayoutFormGroupKind.CheckBox,
                groupLabelText: "Tax classification"),
            new(4, "contact", "Contact: email", PdfLayoutFormControlKind.RadioButton, new(20, 145, 16, 16),
                options: [new("email", "Email")], sourceLabelText: "Email", groupKey: "contact",
                groupKind: PdfLayoutFormGroupKind.RadioButton, groupLabelText: "Preferred contact"),
            new(5, "contact", "Contact: phone", PdfLayoutFormControlKind.RadioButton, new(80, 145, 16, 16),
                options: [new("phone", "Phone")], sourceLabelText: "Phone", groupKey: "contact",
                groupKind: PdfLayoutFormGroupKind.RadioButton, groupLabelText: "Preferred contact"),
            new(6, "country", "Country", PdfLayoutFormControlKind.ComboBox, new(20, 185, 120, 22),
                options: [new("no", "Norway"), new("us", "United States")], sourceLabelText: "Country")
        ];
        PdfLayoutPage page = new(
            1, pageBounds, pageBounds, pageBounds.Width, pageBounds.Height, 0,
            [], [], [], [], [], [], [], [], [], [], formControls: controls);
        PdfLayoutDocument layout = new([page], [], []);

        XDocument first = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        XDocument second = ParseHtml(PdfHtmlConverter.Convert(layout).Html);

        XElement form = Assert.Single(first.Descendants("form"));
        Assert.True(HasClass(form, "pdf-form-page"));
        XElement[] fieldsets = form.Descendants("fieldset").ToArray();
        Assert.Equal(2, fieldsets.Length);
        Assert.Equal(
            ["Tax classification", "Preferred contact"],
            fieldsets.Select(fieldset => Assert.Single(fieldset.Elements("legend")).Value));

        XElement[] emitted = ElementsByClass(first, "pdf-form-control").ToArray();
        XElement[] labels = form.Descendants("label").ToArray();
        Assert.Equal(controls.Length, labels.Length);
        Assert.Equal(controls.Length, labels.Select(label => label.Attribute("for")?.Value).Distinct().Count());
        Assert.All(labels, label =>
        {
            string targetId = Assert.IsType<XAttribute>(label.Attribute("for")).Value;
            Assert.Single(emitted, control => control.Attribute("id")?.Value == targetId);
        });
        Assert.Equal(
            emitted.Select(control => control.Attribute("id")?.Value),
            ElementsByClass(second, "pdf-form-control").Select(control => control.Attribute("id")?.Value));
        Assert.Equal("Full legal name", Assert.Single(labels, label => label.Attribute("for")?.Value == "pdf-field-1-0").Value);
        Assert.Equal("Country", Assert.Single(labels, label => label.Attribute("for")?.Value == "pdf-field-1-6").Value);

        XElement text = Assert.Single(emitted, control => control.Attribute("id")?.Value == "pdf-field-1-0");
        Assert.Equal("text", text.Attribute("type")?.Value);
        Assert.Null(text.Attribute("aria-label"));
        XElement taxFieldset = Assert.Single(fieldsets, fieldset => fieldset.Attribute("data-group-key")?.Value == "tax.c1_1");
        Assert.Equal(2, taxFieldset.Descendants("input").Count(input => input.Attribute("type")?.Value == "checkbox"));
        Assert.Equal(
            ["tax.c1_1[0]", "tax.c1_1[1]"],
            taxFieldset.Descendants("input").Select(input => input.Attribute("name")?.Value));
        XElement radioFieldset = Assert.Single(fieldsets, fieldset => fieldset.Attribute("data-group-key")?.Value == "contact");
        Assert.Equal(2, radioFieldset.Descendants("input").Count(input => input.Attribute("type")?.Value == "radio"));
        Assert.Equal("select", Assert.Single(emitted, control => control.Attribute("name")?.Value == "country").Name.LocalName);

        XElement contradiction = Assert.Single(emitted, control => control.Attribute("name")?.Value == "tax.c1_2[0]");
        Assert.Empty(contradiction.Ancestors("fieldset"));
        Assert.Equal("position:absolute;left:20pt;top:225pt;width:16pt;height:16pt", contradiction.Attribute("style")?.Value);
        Assert.True(
            taxFieldset.Descendants("input").First().IsBefore(contradiction),
            "The non-contiguous fieldset should be emitted at its first authored control.");
    }

    [Fact]
    public async Task Convert_EmitsAccessibleSemanticControlsAndPreservesAuthoredAppearances()
    {
        PdfLayoutRectangle pageBounds = new(0, 0, 612, 792);
        PdfLayoutRectangle textBounds = new(20, 40, 180, 24);
        PdfLayoutFormControl[] controls =
        [
            new(0, "fullName", "Full legal name", PdfLayoutFormControlKind.Text, textBounds,
                ["Erik & Ada"], ["Default"], isReadOnly: true, isRequired: true, maxLength: 40),
            new(1, "accepted", "Accepted", PdfLayoutFormControlKind.CheckBox, new(20, 80, 16, 16),
                ["Yes"], [], [new("Yes", "Yes")], isChecked: true),
            new(2, "contact", "Contact by email", PdfLayoutFormControlKind.RadioButton, new(20, 110, 16, 16),
                ["email"], ["email"], [new("email", "Email")], isChecked: true, isDefaultChecked: true),
            new(3, "country", "Country", PdfLayoutFormControlKind.ComboBox, new(20, 140, 120, 22),
                ["no"], ["us"], [new("us", "United States"), new("no", "Norway")]),
            new(4, "colors", "Colors", PdfLayoutFormControlKind.ListBox, new(20, 180, 120, 60),
                ["red", "blue"], [], [new("red", "Red"), new("blue", "Blue")], isMultiple: true),
            new(5, "approval", "Approval signature", PdfLayoutFormControlKind.Signature, new(20, 260, 180, 50),
                ["Ada Lovelace"]),
            new(6, "secret", "Secret", PdfLayoutFormControlKind.Text, new(20, 330, 180, 24),
                ["initial"], isPassword: true),
            new(7, "notes", "Notes", PdfLayoutFormControlKind.Text, new(20, 370, 180, 24),
                ["Visible value"])
        ];
        PdfLayoutImage textAppearance = new(
            0,
            "text-appearance",
            PdfLayoutImageKind.AnnotationAppearance,
            textBounds,
            new PdfLayoutTransform(1, 0, 0, 1, textBounds.X, textBounds.Y),
            180,
            24,
            8,
            "DeviceRGB",
            true,
            "Widget");
        PdfLayoutImage checkAppearance = new(
            1,
            "check-appearance",
            PdfLayoutImageKind.AnnotationAppearance,
            controls[1].Bounds,
            new PdfLayoutTransform(1, 0, 0, 1, controls[1].Bounds.X, controls[1].Bounds.Y),
            16,
            16,
            8,
            "DeviceRGB",
            true,
            "Widget");
        PdfLayoutImage selectAppearance = new(
            2,
            "select-appearance",
            PdfLayoutImageKind.AnnotationAppearance,
            controls[3].Bounds,
            new PdfLayoutTransform(1, 0, 0, 1, controls[3].Bounds.X, controls[3].Bounds.Y),
            120,
            22,
            8,
            "DeviceRGB",
            true,
            "Widget");
        PdfLayoutImage passwordAppearance = new(
            3,
            "text-appearance",
            PdfLayoutImageKind.AnnotationAppearance,
            controls[6].Bounds,
            new PdfLayoutTransform(1, 0, 0, 1, controls[6].Bounds.X, controls[6].Bounds.Y),
            180,
            24,
            8,
            "DeviceRGB",
            true,
            "Widget");
        PdfLayoutPage page = new(
            1, pageBounds, pageBounds, pageBounds.Width, pageBounds.Height, 0,
            [], [], [], [], [textAppearance, checkAppearance, selectAppearance, passwordAppearance], [], [], [], [], [],
            formControls: controls);
        PdfLayoutDocument layout = new(
            [page],
            [
                new PdfLayoutImageAsset("text-appearance", "assets/images/text.png", "image/png", [1, 2, 3]),
                new PdfLayoutImageAsset("check-appearance", "assets/images/check.png", "image/png", [1, 2, 3]),
                new PdfLayoutImageAsset("select-appearance", "assets/images/select.png", "image/png", [1, 2, 3])
            ],
            []);

        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(converted.Html);
        Assert.Empty(dom.Descendants("mark"));

        XElement[] emitted = ElementsByClass(dom, "pdf-form-control").ToArray();
        Assert.Equal(controls.Length, emitted.Length);
        XElement text = Assert.Single(emitted, element => element.Attribute("name")?.Value == "fullName");
        Assert.Null(text.Attribute("aria-label"));
        Assert.Equal(
            "Full legal name",
            Assert.Single(dom.Descendants("label"), label => label.Attribute("for")?.Value == text.Attribute("id")?.Value).Value);
        Assert.Equal("Erik & Ada", text.Attribute("value")?.Value);
        Assert.Equal("Default", text.Attribute("data-default-value")?.Value);
        Assert.NotNull(text.Attribute("readonly"));
        Assert.NotNull(text.Attribute("required"));
        Assert.Equal("40", text.Attribute("maxlength")?.Value);
        Assert.Contains("left:20pt", text.Attribute("style")?.Value);
        Assert.True(HasClass(text, "pdf-form-control-positioned"));
        Assert.True(HasClass(text, "pdf-form-control-widget"));
        Assert.True(HasClass(text, "pdf-form-control-authored-appearance"));
        Assert.Equal("pdf-image-page-1-placement-0", text.Attribute("data-widget-appearance-id")?.Value);

        XElement checkBox = Assert.Single(emitted, element => element.Attribute("type")?.Value == "checkbox");
        Assert.NotNull(checkBox.Attribute("checked"));
        Assert.True(HasClass(checkBox, "pdf-form-control-widget"));
        Assert.True(HasClass(checkBox, "pdf-form-control-authored-appearance"));
        Assert.False(HasClass(checkBox, "pdf-form-control-positioned"));
        Assert.Equal("pdf-image-page-1-placement-1", checkBox.Attribute("data-widget-appearance-id")?.Value);
        XElement radio = Assert.Single(emitted, element => element.Attribute("type")?.Value == "radio");
        Assert.Equal("contact", radio.Attribute("name")?.Value);
        Assert.Equal("true", radio.Attribute("data-default-checked")?.Value);
        Assert.False(HasClass(radio, "pdf-form-control-authored-appearance"));
        Assert.False(HasClass(radio, "pdf-form-control-positioned"));

        XElement[] selects = emitted.Where(element => element.Name.LocalName == "select").ToArray();
        Assert.Equal(2, selects.Length);
        Assert.Equal("Norway", Assert.Single(selects[0].Elements(), option => option.Attribute("selected") is not null).Value);
        Assert.True(HasClass(selects[0], "pdf-form-control-positioned"));
        Assert.True(HasClass(selects[0], "pdf-form-control-authored-appearance"));
        Assert.True(HasClass(selects[1], "pdf-form-control-positioned"));
        Assert.False(HasClass(selects[1], "pdf-form-control-authored-appearance"));
        Assert.NotNull(selects[1].Attribute("multiple"));

        XElement password = Assert.Single(emitted, element => element.Attribute("type")?.Value == "password");
        Assert.True(HasClass(password, "pdf-form-control-positioned"));
        Assert.True(HasClass(password, "pdf-form-control-authored-appearance"));

        XElement notes = Assert.Single(emitted, element => element.Attribute("name")?.Value == "notes");
        Assert.Equal("Visible value", notes.Attribute("value")?.Value);
        Assert.True(HasClass(notes, "pdf-form-control-positioned"));
        Assert.False(HasClass(notes, "pdf-form-control-authored-appearance"));
        Assert.Null(notes.Attribute("data-widget-appearance-id"));

        XElement signature = Assert.Single(emitted, element => element.Attribute("data-field-kind")?.Value == "signature");
        Assert.Equal("Ada Lovelace", signature.Attribute("value")?.Value);
        Assert.NotNull(signature.Attribute("readonly"));
        Assert.True(HasClass(signature, "pdf-form-control-positioned"));
        Assert.Equal(4, ElementsByClass(dom, "pdf-image").Count());
        Assert.Contains(".pdf-form-control-positioned {", converted.Css,
            StringComparison.Ordinal);
        Assert.Contains(".pdf-form-control-widget {", converted.Css,
            StringComparison.Ordinal);
        Assert.Contains(".pdf-form-control-authored-appearance[type=\"checkbox\"]", converted.Css,
            StringComparison.Ordinal);
        Assert.Contains("document.addEventListener('input', markEdited)", converted.Html, StringComparison.Ordinal);
        Assert.Contains("document.addEventListener('change', markEdited)", converted.Html, StringComparison.Ordinal);

        MethodInfo writeFormControls = Assert.IsAssignableFrom<MethodInfo>(typeof(PdfHtmlConverter).GetMethod(
            "WriteFormControls",
            BindingFlags.NonPublic | BindingFlags.Static));
        StringBuilder flowMarkup = new();
        writeFormControls.Invoke(null, [flowMarkup, page, 1f, false]);
        XDocument flowDom = ParseHtml("<html><body>" + flowMarkup + "</body></html>");
        Assert.Single(ElementsByClass(flowDom, "pdf-form-controls-flow"));
        Assert.All(ElementsByClass(flowDom, "pdf-form-control"), control =>
        {
            Assert.False(HasClass(control, "pdf-form-control-positioned"));
            Assert.False(HasClass(control, "pdf-form-control-authored-appearance"));
            Assert.Null(control.Attribute("data-widget-appearance-id"));
        });

        PdfHtmlDocument continuous = PdfHtmlConverter.Convert(layout, new PdfHtmlOptions
        {
            TextMode = PdfHtmlTextMode.Semantic,
            SemanticPageMode = PdfHtmlSemanticPageMode.ContinuousFlow
        });
        XDocument continuousDom = ParseHtml(continuous.Html);
        Assert.Equal(controls.Length, ElementsByClass(continuousDom, "pdf-form-control").Count());
        Assert.Single(ElementsByClass(continuousDom, "pdf-semantic-layout-fallback-page"));
        Assert.Empty(ElementsByClass(continuousDom, "pdf-form-controls-flow"));

        using TempDirectory tempDirectory = new();
        converted.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync();
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        ILocator passwordControl = browserPage.Locator("[name='secret']");
        ILocator textImage = browserPage.Locator("#pdf-image-page-1-placement-0");
        ILocator passwordImage = browserPage.Locator("#pdf-image-page-1-placement-3");
        Assert.Equal("text-appearance", await textImage.GetAttributeAsync("data-asset-id"));
        Assert.Equal("text-appearance", await passwordImage.GetAttributeAsync("data-asset-id"));
        Assert.False(await passwordControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-edited')"));
        Assert.False(await passwordImage.EvaluateAsync<bool>("element => element.classList.contains('pdf-widget-appearance-hidden')"));
        await passwordControl.FocusAsync();
        Assert.True(await passwordControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-active')"));
        Assert.Equal("2px", await passwordControl.EvaluateAsync<string>("element => getComputedStyle(element).outlineWidth"));
        Assert.True(await passwordImage.EvaluateAsync<bool>("element => element.classList.contains('pdf-widget-appearance-hidden')"));
        Assert.False(await textImage.EvaluateAsync<bool>("element => element.classList.contains('pdf-widget-appearance-hidden')"));
        await passwordControl.FillAsync("changed");
        await passwordControl.EvaluateAsync("element => element.blur()");
        Assert.True(await passwordControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-edited')"));
        Assert.False(await passwordControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-active')"));
        Assert.Equal("none", await passwordControl.EvaluateAsync<string>("element => getComputedStyle(element).outlineStyle"));
        Assert.True(await passwordImage.EvaluateAsync<bool>("element => element.classList.contains('pdf-widget-appearance-hidden')"));
        Assert.Equal("changed", await passwordControl.InputValueAsync());

        ILocator checkControl = browserPage.Locator("[name='accepted']");
        ILocator checkImage = browserPage.Locator("#pdf-image-page-1-placement-1");
        Assert.Equal("0", await checkControl.EvaluateAsync<string>("element => getComputedStyle(element).opacity"));
        await checkControl.ClickAsync();
        Assert.True(await checkControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-edited')"));
        Assert.True(await checkImage.EvaluateAsync<bool>("element => element.classList.contains('pdf-widget-appearance-hidden')"));
        Assert.Equal("1", await checkControl.EvaluateAsync<string>("element => getComputedStyle(element).opacity"));

        ILocator notesControl = browserPage.Locator("[name='notes']");
        Assert.Equal("Visible value", await notesControl.InputValueAsync());
        Assert.Equal("none", await notesControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.NotEqual("rgba(0, 0, 0, 0)", await notesControl.EvaluateAsync<string>("element => getComputedStyle(element).color"));
        await notesControl.FocusAsync();
        Assert.True(await notesControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-active')"));
        await notesControl.FillAsync("Edited value");
        await notesControl.EvaluateAsync("element => element.blur()");
        Assert.True(await notesControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-edited')"));
        Assert.Equal("Edited value", await notesControl.InputValueAsync());
        Assert.Equal("none", await notesControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.Equal("none", await notesControl.EvaluateAsync<string>("element => getComputedStyle(element).outlineStyle"));

        ILocator listControl = browserPage.Locator("[name='colors']");
        Assert.Equal("none", await listControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.Equal("rgba(0, 0, 0, 0)", await listControl.EvaluateAsync<string>("element => getComputedStyle(element).backgroundColor"));
        Assert.False(await listControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-authored-appearance')"));
        Assert.Null(await listControl.GetAttributeAsync("data-widget-appearance-id"));
        await listControl.FocusAsync();
        Assert.True(await listControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-active')"));
        Assert.Equal("none", await listControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.Equal("2px", await listControl.EvaluateAsync<string>("element => getComputedStyle(element).outlineWidth"));
        await listControl.EvaluateAsync("element => element.dispatchEvent(new Event('change', { bubbles: true }))");
        await listControl.EvaluateAsync("element => element.blur()");
        Assert.True(await listControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-edited')"));
        Assert.False(await listControl.EvaluateAsync<bool>("element => element.classList.contains('pdf-form-control-active')"));
        Assert.Equal("none", await listControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.Equal("none", await listControl.EvaluateAsync<string>("element => getComputedStyle(element).outlineStyle"));
    }

    [Fact]
    public async Task Convert_FillableFixtureClipsControlsWithoutCoveringLabelsOrRules()
    {
        using PDDocument document = CreateOverlappingFormControlDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        PdfLayoutFormControl textLayout = Assert.Single(
            layoutPage.FormControls,
            control => control.Name == "placeOfBirth");
        PdfLayoutFormControl checkLayout = Assert.Single(
            layoutPage.FormControls,
            control => control.Name == "confirmed");
        PdfHtmlDocument converted = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(converted.Html);

        XElement textElement = Assert.Single(
            ElementsByClass(dom, "pdf-form-control"),
            element => element.Attribute("name")?.Value == "placeOfBirth");
        XElement checkElement = Assert.Single(
            ElementsByClass(dom, "pdf-form-control"),
            element => element.Attribute("name")?.Value == "confirmed");
        Assert.True(HasClass(textElement, "pdf-form-control-widget"));
        Assert.True(HasClass(textElement, "pdf-form-control-positioned"));
        Assert.True(HasClass(checkElement, "pdf-form-control-widget"));

        using TempDirectory tempDirectory = new();
        converted.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage browserPage = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await browserPage.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        ILocator pageLocator = browserPage.Locator(".pdf-page");
        ILocator textControl = browserPage.Locator("[name='placeOfBirth']");
        ILocator checkControl = browserPage.Locator("[name='confirmed']");
        ILocator prompt = browserPage.Locator(".pdf-text-run")
            .Filter(new LocatorFilterOptions { HasText = "PLACE OF BIRTH" });
        ILocator checkCaption = browserPage.Locator(".pdf-text-run")
            .Filter(new LocatorFilterOptions { HasText = "Confirmed" });
        ILocator rule = browserPage.Locator(".pdf-vector-layer path[data-path-index]");
        LocatorBoundingBoxResult pageBox = await pageLocator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Page did not render a bounding box.");
        LocatorBoundingBoxResult textBox = await textControl.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Text control did not render a bounding box.");
        LocatorBoundingBoxResult checkBox = await checkControl.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Check box did not render a bounding box.");
        LocatorBoundingBoxResult promptBox = await prompt.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Prompt did not render a bounding box.");
        LocatorBoundingBoxResult checkCaptionBox = await checkCaption.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Check box caption did not render a bounding box.");
        LocatorBoundingBoxResult ruleBox = await rule.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Rule did not render a bounding box.");

        const float cssPixelsPerPoint = 96f / 72f;
        const float tolerancePx = 1f;
        AssertControlGeometry(pageBox, textBox, textLayout.Bounds, cssPixelsPerPoint, tolerancePx);
        AssertControlGeometry(pageBox, checkBox, checkLayout.Bounds, cssPixelsPerPoint, tolerancePx);
        Assert.True(RectanglesOverlap(textBox, promptBox), "The fixture prompt must intersect the authored text widget.");
        Assert.True(RectanglesOverlap(textBox, ruleBox), "The fixture rule must intersect the authored text widget.");
        Assert.True(checkCaptionBox.X >= checkBox.X + checkBox.Width);
        AssertWithin(
            3f,
            (float)(checkBox.Y + checkBox.Height / 2),
            (float)(checkCaptionBox.Y + checkCaptionBox.Height / 2));
        Assert.Equal("rgba(0, 0, 0, 0)",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).backgroundColor"));
        Assert.Equal("none",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        string overflow = await textControl.EvaluateAsync<string>("element => getComputedStyle(element).overflow");
        Assert.True(overflow is "clip" or "hidden");
        Assert.NotEqual("none",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).clipPath"));

        await textControl.FocusAsync();
        Assert.Equal("rgba(0, 0, 0, 0)",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).backgroundColor"));
        Assert.Equal("none",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.Equal("2px",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).outlineWidth"));
        await textControl.FillAsync("Oslo, Norway");
        await textControl.EvaluateAsync("element => element.blur()");
        Assert.Equal("rgba(0, 0, 0, 0)",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).backgroundColor"));
        Assert.Equal("none",
            await textControl.EvaluateAsync<string>("element => getComputedStyle(element).borderStyle"));
        Assert.True(await prompt.IsVisibleAsync());
        Assert.NotEqual("hidden",
            await rule.EvaluateAsync<string>("element => getComputedStyle(element).visibility"));
        Assert.NotEqual("none",
            await rule.EvaluateAsync<string>("element => getComputedStyle(element).display"));

        LocatorBoundingBoxResult editedTextBox = await textControl.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Edited text control did not render a bounding box.");
        AssertControlGeometry(pageBox, editedTextBox, textLayout.Bounds, cssPixelsPerPoint, tolerancePx);
        await checkControl.ClickAsync();
        LocatorBoundingBoxResult editedCheckBox = await checkControl.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Edited check box did not render a bounding box.");
        AssertControlGeometry(pageBox, editedCheckBox, checkLayout.Bounds, cssPixelsPerPoint, tolerancePx);
    }

    [Fact]
    public async Task Convert_RenderedInHeadlessBrowserMatchesLayoutGeometry()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (Browser geometry) Tj
            0 -24 Td
            (Second browser line) Tj
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        string artifactDirectory = ArtifactDirectory(nameof(Convert_RenderedInHeadlessBrowserMatchesLayoutGeometry));
        BrowserRenderComparison comparison = await CompareRenderedGeometryAsync(document, layout, page);
        if (comparison.Mismatches.Count > 0)
        {
            await WriteBrowserMismatchArtifactsAsync(html, page, artifactDirectory, comparison);
        }

        Assert.True(
            comparison.Mismatches.Count == 0,
            string.Join(Environment.NewLine, comparison.Mismatches) + Environment.NewLine + $"Artifacts: {artifactDirectory}");
    }

    [Fact]
    public void Convert_EmitsLinkOverlayWithUriAndBounds()
    {
        using PDDocument document = CreateLinkedTextDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);

        XElement link = Assert.Single(ElementsByClass(dom, "pdf-link-overlay"));
        Assert.Equal("https://example.com/pdfbox", link.Attribute("href")?.Value);
        Assert.Equal("uri", link.Attribute("data-link-kind")?.Value);
        Assert.Equal("https://example.com/pdfbox", link.Attribute("data-uri")?.Value);
        Assert.Equal("https://example.com/pdfbox", link.Attribute("aria-label")?.Value);
        Dictionary<string, string> style = ParseStyle(link.Attribute("style")?.Value ?? "");
        Assert.Equal("absolute", style["position"]);
        AssertClose(72, ParsePoints(style["left"]));
        AssertClose(88, ParsePoints(style["top"]));
        AssertClose(120, ParsePoints(style["width"]));
        AssertClose(24, ParsePoints(style["height"]));
    }

    [Fact]
    public async Task Convert_RenderedLinkOverlayInHeadlessBrowserMatchesLayoutGeometry()
    {
        using PDDocument document = CreateLinkedTextDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        const float cssPixelsPerPoint = 96f / 72f;
        const float tolerancePx = 1.0f;
        PdfLayoutLink layoutLink = Assert.Single(Assert.Single(layout.Pages).Links);
        LocatorBoundingBoxResult pageBox = await page.Locator(".pdf-page").BoundingBoxAsync()
            ?? throw new InvalidOperationException("Page did not render a bounding box.");
        LocatorBoundingBoxResult linkBox = await page.Locator(".pdf-link-overlay").BoundingBoxAsync()
            ?? throw new InvalidOperationException("Link overlay did not render a bounding box.");

        AssertWithin(tolerancePx, layoutLink.Bounds.X * cssPixelsPerPoint, (float)(linkBox.X - pageBox.X));
        AssertWithin(tolerancePx, layoutLink.Bounds.Y * cssPixelsPerPoint, (float)(linkBox.Y - pageBox.Y));
        AssertWithin(tolerancePx, layoutLink.Bounds.Width * cssPixelsPerPoint, (float)linkBox.Width);
        AssertWithin(tolerancePx, layoutLink.Bounds.Height * cssPixelsPerPoint, (float)linkBox.Height);
    }

    [Fact]
    public void Convert_EmitsImageElementWithExportedAssetAndBounds()
    {
        using PDDocument document = CreateImageDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);

        Assert.Empty(layout.Diagnostics);
        PdfHtmlAsset asset = Assert.Single(html.Assets);
        Assert.Equal("assets/images/page-1-image-0.png", asset.RelativePath);
        Assert.Equal("image/png", asset.ContentType);
        Assert.Equal((2, 2), PngDimensions(asset.Data));
        XElement image = Assert.Single(ElementsByClass(dom, "pdf-image"));
        Assert.Equal(asset.RelativePath, image.Attribute("src")?.Value);
        Assert.Equal("page-1-image-0", image.Attribute("data-asset-id")?.Value);
        Assert.Equal("Im0", image.Attribute("data-source-name")?.Value);
        Dictionary<string, string> style = ParseStyle(image.Attribute("style")?.Value ?? "");
        Assert.Equal("absolute", style["position"]);
        AssertClose(72, ParsePoints(style["left"]));
        AssertClose(132, ParsePoints(style["top"]));
        AssertClose(120, ParsePoints(style["width"]));
        AssertClose(60, ParsePoints(style["height"]));
    }

    [Fact]
    public void Convert_ExplicitStrictPolicyPreservesSupportedDesktopOutput()
    {
        Assert.True(RenderingBackend.IsRegistered);
        using PDDocument defaultDocument = CreateImageDocument();
        using PDDocument strictDocument = CreateImageDocument();
        PdfLayoutDocument defaultLayout = PdfLayoutExtractor.Extract(defaultDocument, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutDocument strictLayout = PdfLayoutExtractor.Extract(strictDocument, new PdfLayoutOptions
        {
            IncludeImageAssets = true,
            ImageExportPolicy = PdfImageExportPolicy.Strict
        });

        PdfHtmlDocument defaultHtml = PdfHtmlConverter.Convert(defaultLayout);
        PdfHtmlDocument strictHtml = PdfHtmlConverter.Convert(strictLayout);

        Assert.Empty(defaultLayout.Diagnostics);
        Assert.Empty(strictLayout.Diagnostics);
        Assert.Equal(defaultHtml.Html, strictHtml.Html);
        Assert.Equal(defaultHtml.Css, strictHtml.Css);
        PdfHtmlAsset defaultAsset = Assert.Single(defaultHtml.Assets);
        PdfHtmlAsset strictAsset = Assert.Single(strictHtml.Assets);
        Assert.Equal(defaultAsset.RelativePath, strictAsset.RelativePath);
        Assert.Equal(defaultAsset.ContentType, strictAsset.ContentType);
        Assert.Equal(defaultAsset.Data, strictAsset.Data);
    }

    [Fact]
    public void Convert_ReusedImageAssetIsDeterministicAndNotDuplicated()
    {
        using PDDocument document = CreateRepeatedImageDocument();
        PdfLayoutOptions options = new()
        {
            IncludeImageAssets = true
        };

        PdfLayoutDocument firstLayout = PdfLayoutExtractor.Extract(document, options);
        PdfLayoutDocument secondLayout = PdfLayoutExtractor.Extract(document, options);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(firstLayout);
        XDocument dom = ParseHtml(html.Html);

        PdfLayoutImage[] placements = Assert.Single(firstLayout.Pages).Images.ToArray();
        Assert.Equal(2, placements.Length);
        Assert.Equal("page-1-image-0", placements[0].AssetId);
        Assert.All(placements, image => Assert.Equal(placements[0].AssetId, image.AssetId));
        Assert.NotEqual(placements[0].Bounds.X, placements[1].Bounds.X);
        PdfLayoutImageAsset asset = Assert.Single(firstLayout.ImageAssets);
        Assert.Equal(placements[0].AssetId, asset.AssetId);
        Assert.Equal("assets/images/page-1-image-0.png", asset.RelativePath);

        Assert.Equal(
            firstLayout.Pages.SelectMany(page => page.Images).Select(image => image.AssetId),
            secondLayout.Pages.SelectMany(page => page.Images).Select(image => image.AssetId));
        PdfLayoutImageAsset secondAsset = Assert.Single(secondLayout.ImageAssets);
        Assert.Equal(asset.AssetId, secondAsset.AssetId);
        Assert.Equal(asset.RelativePath, secondAsset.RelativePath);
        Assert.Equal(asset.Data, secondAsset.Data);

        PdfHtmlAsset htmlAsset = Assert.Single(html.Assets);
        Assert.Equal(asset.RelativePath, htmlAsset.RelativePath);
        XElement[] images = ElementsByClass(dom, "pdf-image").ToArray();
        Assert.Equal(2, images.Length);
        Assert.All(images, image =>
        {
            Assert.Equal(asset.AssetId, image.Attribute("data-asset-id")?.Value);
            Assert.Equal(asset.RelativePath, image.Attribute("src")?.Value);
        });

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        string imageDirectory = Path.Combine(tempDirectory.Path, "assets", "images");
        Assert.Equal(
            [Path.GetFileName(asset.RelativePath)],
            Directory.GetFiles(imageDirectory).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Convert_EmbeddedTrueTypeFont_ExportsAndLoadsFontFace()
    {
        byte[] sourceFont = File.ReadAllBytes(FixturePath("LiberationSans-Regular.ttf"));
        using PDDocument document = CreateEmbeddedTrueTypeDocument(sourceFont);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeFontAssets = true
        });

        PdfLayoutFontAsset font = Assert.Single(layout.FontAssets);
        Assert.Contains("EmbeddedLiberation", font.FontNames);
        Assert.Equal("font/ttf", font.ContentType);
        Assert.Equal("truetype", font.CssFormat);
        Assert.Equal(sourceFont, font.Data);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        PdfHtmlAsset exported = Assert.Single(html.Assets, asset => asset.RelativePath == font.RelativePath);
        Assert.Equal(sourceFont, exported.Data);
        Assert.Contains("@font-face{font-family:'EmbeddedLiberation'", html.Css, StringComparison.Ordinal);
        Assert.Contains("src:url('fonts/", html.Css, StringComparison.Ordinal);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync();
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        bool loaded = await page.EvaluateAsync<bool>(
            "() => document.fonts.ready.then(() => Array.from(document.fonts).some(font => font.family === 'EmbeddedLiberation' && font.status === 'loaded'))");
        Assert.True(loaded, "The generated @font-face must load the embedded font from the emitted asset.");
    }

    [Fact]
    public async Task OpenTypeCffWriter_WrapsRawCffAndLoadsFontFace()
    {
        byte[] rawCff = CreateMinimalRawType1Cff();
        CFFType1Font cffFont = Assert.IsType<CFFType1Font>(new CFFParser().Parse(rawCff).Single());
        Assert.True(
            OpenTypeCffWriter.TryCreate(
                cffFont,
                rawCff,
                "RawCff",
                new Dictionary<int, int> { ['A'] = 1 },
                400,
                italic: false,
                out byte[] fontData,
                out string? failureReason),
            failureReason);
        Assert.True(fontData.AsSpan().StartsWith("OTTO"u8));
        Assert.IsType<OpenTypeFont>(new OTFParser().Parse(fontData));

        using TempDirectory tempDirectory = new();
        File.WriteAllBytes(Path.Combine(tempDirectory.Path, "raw-cff.otf"), fontData);
        File.WriteAllText(
            Path.Combine(tempDirectory.Path, "index.html"),
            """
            <!doctype html>
            <style>
              @font-face { font-family: 'RawCffWebFont'; src: url('raw-cff.otf') format('opentype'); }
              body { font-family: 'RawCffWebFont'; }
            </style>
            <span>A</span>
            """);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync();
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        string fontState = await page.EvaluateAsync<string>(
            "() => document.fonts.ready.then(() => JSON.stringify(Array.from(document.fonts).filter(font => font.family === 'RawCffWebFont').map(font => ({ status: font.status, family: font.family }))))");
        IReadOnlyList<IConsoleMessage> consoleMessages = await page.ConsoleMessagesAsync();
        Assert.True(
            fontState.Contains("\"status\":\"loaded\"", StringComparison.Ordinal),
            $"Browser font state: {fontState}; console: {string.Join(" | ", consoleMessages.Select(message => message.Text))}");
    }

    [Fact]
    public void Convert_GlyphOutlineFallback_EmitsOriginalSvgPath()
    {
        PdfLayoutColor black = new(0, 0, 0, 1, "DeviceRGB");
        PdfTextGlyph glyph = new("A", "EmbeddedCff", 12, 0, new PdfLayoutRectangle(72, 72, 8, 12), black)
        {
            Outline =
            [
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, 72, 84, 0, 0, 0, 0),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 76, 72, 0, 0, 0, 0),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, 80, 84, 0, 0, 0, 0),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0, 0, 0, 0, 0, 0)
            ]
        };
        PdfTextRun run = new("A", "EmbeddedCff", 12, 0, glyph.Bounds, black, [glyph]);
        PdfTextLine line = new("A", glyph.Bounds, [run]);
        PdfTextBlock block = new("A", glyph.Bounds, [line]);
        PdfLayoutPage page = new(
            1,
            new PdfLayoutRectangle(0, 0, 612, 792),
            new PdfLayoutRectangle(0, 0, 612, 792),
            612,
            792,
            0,
            [glyph],
            [run],
            [line],
            [block],
            [],
            [],
            [],
            [],
            []);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(new PdfLayoutDocument([page], []));

        Assert.Contains("pdf-text-run-outline", html.Html, StringComparison.Ordinal);
        Assert.Contains("d=\"M 0 12 L 4 0 L 8 12 Z\"", html.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("textLength=\"8\"", html.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Convert_EmitsInlineImageElementWithExportedAsset()
    {
        using PDDocument document = CreateInlineImageDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);

        PdfLayoutImage layoutImage = Assert.Single(Assert.Single(layout.Pages).Images);
        Assert.Equal(PdfLayoutImageKind.InlineImage, layoutImage.Kind);
        Assert.Empty(layout.Diagnostics);
        PdfHtmlAsset asset = Assert.Single(html.Assets);
        Assert.Equal("assets/images/page-1-image-0.png", asset.RelativePath);
        Assert.Equal((2, 2), PngDimensions(asset.Data));
        XElement image = Assert.Single(ElementsByClass(dom, "pdf-image"));
        Assert.Equal(asset.RelativePath, image.Attribute("src")?.Value);
        Assert.Equal("page-1-image-0", image.Attribute("data-asset-id")?.Value);
        Assert.Null(image.Attribute("data-source-name"));
    }

    [Fact]
    public void Convert_PaintsContainingVectorBackdropsBeforeImages()
    {
        using PDDocument document = CreateImageWithVectorBackdropDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement page = Assert.Single(ElementsByClass(dom, "pdf-page"));
        XElement image = Assert.Single(ElementsByClass(dom, "pdf-image"));
        XElement[] vectorLayers = page.Elements()
            .Where(element => HasClass(element, "pdf-vector-layer"))
            .ToArray();
        Assert.Equal(2, vectorLayers.Length);
        XElement backdropLayer = vectorLayers[0];
        XElement foregroundLayer = vectorLayers[1];

        Assert.Equal("paint-0", backdropLayer.Attribute("data-vector-layer")?.Value);
        Assert.Equal("paint-1", foregroundLayer.Attribute("data-vector-layer")?.Value);
        Assert.Equal("0", Assert.Single(backdropLayer.Descendants(),
                element => element.Name.LocalName == "path" && element.Attribute("data-path-index") != null)
            .Attribute("data-path-index")?.Value);
        Assert.Equal("1", Assert.Single(foregroundLayer.Descendants(),
                element => element.Name.LocalName == "path" && element.Attribute("data-path-index") != null)
            .Attribute("data-path-index")?.Value);

        XElement[] children = page.Elements().ToArray();
        Assert.True(Array.IndexOf(children, backdropLayer) < Array.IndexOf(children, image));
        Assert.True(Array.IndexOf(children, image) < Array.IndexOf(children, foregroundLayer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Convert_PreservesImageAndVectorContentStreamOrder(bool imageFirst)
    {
        using PDDocument document = CreateImageAndVectorDocument(imageFirst);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });

        XDocument dom = ParseHtml(PdfHtmlConverter.Convert(layout).Html);
        XElement page = Assert.Single(ElementsByClass(dom, "pdf-page"));
        XElement image = Assert.Single(ElementsByClass(dom, "pdf-image"));
        XElement vector = Assert.Single(ElementsByClass(dom, "pdf-vector-layer"));
        XElement[] children = page.Elements().ToArray();

        Assert.Equal(
            imageFirst,
            Array.IndexOf(children, image) < Array.IndexOf(children, vector));
    }

    [Fact]
    public async Task Convert_OrderedGraphicLayersMatchSourcePixelsInHeadlessBrowser()
    {
        using PDDocument document = CreateLayeredArtworkDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);
        XElement image = Assert.Single(ElementsByClass(dom, "pdf-image"));
        XElement shading = Assert.Single(ElementsByClass(dom, "pdf-shading-layer"));
        XElement vector = Assert.Single(ElementsByClass(dom, "pdf-vector-layer"));
        Assert.Equal("0", ParseStyle(image.Attribute("style")?.Value ?? "")["z-index"]);
        Assert.Equal("1", ParseStyle(shading.Attribute("style")?.Value ?? "")["z-index"]);
        Assert.Equal("2", ParseStyle(vector.Attribute("style")?.Value ?? "")["z-index"]);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);
        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        BrowserRenderComparison comparison = await CompareRenderedGeometryAsync(document, layout, page);
        Assert.True(comparison.Mismatches.Count == 0, string.Join(Environment.NewLine, comparison.Mismatches));
    }

    [Fact]
    public void Convert_SemanticFigureGraphicsPreserveContentStreamOrder()
    {
        using PDDocument document = CreateImageWithVectorBackdropDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfLayoutPage page = Assert.Single(layout.Pages);
        IReadOnlyDictionary<string, PdfLayoutImageAsset> imageAssets =
            layout.ImageAssets.ToDictionary(static asset => asset.AssetId);
        MethodInfo writer = Assert.IsAssignableFrom<MethodInfo>(typeof(PdfHtmlConverter).GetMethod(
            "WriteSemanticFigureGraphics",
            BindingFlags.NonPublic | BindingFlags.Static));
        StringBuilder markup = new();

        writer.Invoke(
            null,
            [markup, page, page.Images, page.Paths, imageAssets, "test-figure"]);

        XDocument dom = ParseHtml("<html><body><svg>" + markup + "</svg></body></html>");
        XElement[] painted = dom.Descendants()
            .Where(element =>
                element.Name.LocalName == "image" ||
                element.Name.LocalName == "path" && element.Attribute("data-path-index") is not null)
            .ToArray();
        Assert.Equal(["path", "image", "path"], painted.Select(static element => element.Name.LocalName));
        Assert.Equal("0", painted[0].Attribute("data-path-index")?.Value);
        Assert.Equal("1", painted[2].Attribute("data-path-index")?.Value);
    }

    [Fact]
    public async Task Convert_RenderedImageInHeadlessBrowserMatchesLayoutGeometry()
    {
        using PDDocument document = CreateImageDocument();
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        });
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        const float cssPixelsPerPoint = 96f / 72f;
        const float tolerancePx = 1.0f;
        PdfLayoutImage layoutImage = Assert.Single(Assert.Single(layout.Pages).Images);
        ILocator pageLocator = page.Locator(".pdf-page");
        ILocator imageLocator = page.Locator(".pdf-image");
        await imageLocator.WaitForAsync();
        LocatorBoundingBoxResult pageBox = await pageLocator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Page did not render a bounding box.");
        LocatorBoundingBoxResult imageBox = await imageLocator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Image did not render a bounding box.");

        AssertWithin(tolerancePx, layoutImage.Bounds.X * cssPixelsPerPoint, (float)(imageBox.X - pageBox.X));
        AssertWithin(tolerancePx, layoutImage.Bounds.Y * cssPixelsPerPoint, (float)(imageBox.Y - pageBox.Y));
        AssertWithin(tolerancePx, layoutImage.Bounds.Width * cssPixelsPerPoint, (float)imageBox.Width);
        AssertWithin(tolerancePx, layoutImage.Bounds.Height * cssPixelsPerPoint, (float)imageBox.Height);
    }

    [Fact]
    public void Convert_EmitsVectorSvgOverlayWithPathStyle()
    {
        using PDDocument document = CreateTextDocument("""
            q
            2 w
            1 0 0 RG
            0.1 0.6 0.2 rg
            72 600 120 60 re
            B
            Q
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);
        XDocument dom = ParseHtml(html.Html);

        XElement svg = Assert.Single(ElementsByClass(dom, "pdf-vector-layer"));
        Assert.Equal("1", svg.Attribute("data-path-count")?.Value);
        Assert.Equal("0 0 612 792", svg.Attribute("viewBox")?.Value);
        XElement path = Assert.Single(dom.Descendants("path"), element => element.Attribute("data-path-index") != null);
        Assert.Equal("0", path.Attribute("data-path-index")?.Value);
        Assert.Equal("M 72 192 L 192 192 L 192 132 L 72 132 Z", path.Attribute("d")?.Value);
        Assert.Equal("#1A9933", path.Attribute("fill")?.Value);
        Assert.Equal("1", path.Attribute("fill-opacity")?.Value);
        Assert.Equal("nonzero", path.Attribute("fill-rule")?.Value);
        Assert.Equal("#FF0000", path.Attribute("stroke")?.Value);
        Assert.Equal("2", path.Attribute("stroke-width")?.Value);
        Assert.Equal("butt", path.Attribute("stroke-linecap")?.Value);
        Assert.Equal("miter", path.Attribute("stroke-linejoin")?.Value);
    }

    [Fact]
    public async Task Convert_RenderedVectorPathInHeadlessBrowserMatchesLayoutGeometry()
    {
        using PDDocument document = CreateTextDocument("""
            0.1 0.6 0.2 rg
            72 600 120 60 re
            f
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(layout);

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        IPage page = await browser.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = 1000,
                Height = 1200
            }
        });
        await page.GotoAsync(new Uri(Path.Combine(tempDirectory.Path, "index.html")).AbsoluteUri);

        const float cssPixelsPerPoint = 96f / 72f;
        const float tolerancePx = 1.0f;
        PdfLayoutPath layoutPath = Assert.Single(Assert.Single(layout.Pages).Paths);
        ILocator pageLocator = page.Locator(".pdf-page");
        ILocator pathLocator = page.Locator("[data-path-index]");
        await pathLocator.WaitForAsync();
        LocatorBoundingBoxResult pageBox = await pageLocator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Page did not render a bounding box.");
        LocatorBoundingBoxResult pathBox = await pathLocator.BoundingBoxAsync()
            ?? throw new InvalidOperationException("Vector path did not render a bounding box.");

        List<string> mismatches = [];
        AddMismatchIfOutsideTolerance(mismatches, "vector path x", layoutPath.Bounds.X * cssPixelsPerPoint, (float)(pathBox.X - pageBox.X), tolerancePx);
        AddMismatchIfOutsideTolerance(mismatches, "vector path y", layoutPath.Bounds.Y * cssPixelsPerPoint, (float)(pathBox.Y - pageBox.Y), tolerancePx);
        AddMismatchIfOutsideTolerance(mismatches, "vector path width", layoutPath.Bounds.Width * cssPixelsPerPoint, (float)pathBox.Width, tolerancePx);
        AddMismatchIfOutsideTolerance(mismatches, "vector path height", layoutPath.Bounds.Height * cssPixelsPerPoint, (float)pathBox.Height, tolerancePx);

        if (mismatches.Count > 0)
        {
            string artifactDirectory = ArtifactDirectory(nameof(Convert_RenderedVectorPathInHeadlessBrowserMatchesLayoutGeometry));
            await WriteGeometryMismatchArtifactsAsync(html, page, artifactDirectory, mismatches);
        }

        Assert.True(
            mismatches.Count == 0,
            string.Join(Environment.NewLine, mismatches) + Environment.NewLine +
            $"Artifacts: {ArtifactDirectory(nameof(Convert_RenderedVectorPathInHeadlessBrowserMatchesLayoutGeometry))}");
    }

    [Fact]
    public void WriteToDirectory_EmitsStableFilesWithNoBrokenLocalReferences()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (Assets) Tj
            ET
            """);
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document));

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        string indexPath = Path.Combine(tempDirectory.Path, "index.html");
        string cssPath = Path.Combine(tempDirectory.Path, "assets", "pdfbox-net-fixed.css");
        Assert.True(File.Exists(indexPath));
        Assert.True(File.Exists(cssPath));
        Assert.Empty(BrokenLocalReferences(indexPath));
    }

    [Fact]
    public void WriteToDirectory_LinkOverlayDoesNotCreateBrokenLocalReference()
    {
        using PDDocument document = CreateLinkedTextDocument();
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document));

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        Assert.Empty(BrokenLocalReferences(Path.Combine(tempDirectory.Path, "index.html")));
    }

    [Fact]
    public void WriteToDirectory_ImageAssetDoesNotCreateBrokenLocalReference()
    {
        using PDDocument document = CreateImageDocument();
        PdfHtmlDocument html = PdfHtmlConverter.Convert(PdfLayoutExtractor.Extract(document, new PdfLayoutOptions
        {
            IncludeImageAssets = true
        }));

        using TempDirectory tempDirectory = new();
        html.WriteToDirectory(tempDirectory.Path);

        string indexPath = Path.Combine(tempDirectory.Path, "index.html");
        Assert.Empty(BrokenLocalReferences(indexPath));
        PdfHtmlAsset asset = Assert.Single(html.Assets);
        string assetPath = Path.Combine(tempDirectory.Path, asset.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(assetPath));
        Assert.Equal(asset.Data, File.ReadAllBytes(assetPath));
    }

    [Fact]
    public void Convert_OutputIsDeterministic()
    {
        using PDDocument document = CreateTextDocument("""
            BT
            /F1 12 Tf
            72 700 Td
            (Stable) Tj
            ET
            """);
        PdfLayoutDocument layout = PdfLayoutExtractor.Extract(document);

        PdfHtmlDocument first = PdfHtmlConverter.Convert(layout);
        PdfHtmlDocument second = PdfHtmlConverter.Convert(layout);

        Assert.Equal(first.Html, second.Html);
        Assert.Equal(first.Css, second.Css);
        Assert.Equal(first.CssPath, second.CssPath);
    }

    private static async Task<BrowserRenderComparison> CompareRenderedGeometryAsync(
        PDDocument document,
        PdfLayoutDocument layout,
        IPage page)
    {
        const float cssPixelsPerPoint = 96f / 72f;
        const float geometryTolerancePx = 1.0f;

        List<string> mismatches = new();
        PdfLayoutPage layoutPage = Assert.Single(layout.Pages);
        ILocator pageLocator = page.Locator(".pdf-page");
        LocatorBoundingBoxResult? pageBox = await pageLocator.BoundingBoxAsync();
        if (pageBox == null)
        {
            return new BrowserRenderComparison(["No .pdf-page element was rendered."], [], []);
        }

        float expectedPageWidth = layoutPage.Width * cssPixelsPerPoint;
        float expectedPageHeight = layoutPage.Height * cssPixelsPerPoint;
        AddMismatchIfOutsideTolerance(mismatches, "page width", expectedPageWidth, (float)pageBox.Width, geometryTolerancePx);
        AddMismatchIfOutsideTolerance(mismatches, "page height", expectedPageHeight, (float)pageBox.Height, geometryTolerancePx);

        byte[] pageScreenshot = await pageLocator.ScreenshotAsync();
        (int screenshotWidth, int screenshotHeight) = PngDimensions(pageScreenshot);
        AddMismatchIfOutsideTolerance(mismatches, "page screenshot width", expectedPageWidth, screenshotWidth, 1.0f);
        AddMismatchIfOutsideTolerance(mismatches, "page screenshot height", expectedPageHeight, screenshotHeight, 1.0f);

        using BufferedImage browserPage = DecodePng(pageScreenshot);
        using BufferedImage pdfPage = new PDFRenderer(document).RenderImageWithDPI(0, 96f, ImageType.RGB);
        byte[] pdfPagePng = RenderingBackend.Current.ImageCodec.Encode(pdfPage, EncodedImageFormat.Png, 100);
        AddMismatchIfOutsideTolerance(mismatches, "PDF render width", pdfPage.Width, browserPage.Width, 0);
        AddMismatchIfOutsideTolerance(mismatches, "PDF render height", pdfPage.Height, browserPage.Height, 0);
        if (pdfPage.Width == browserPage.Width && pdfPage.Height == browserPage.Height)
        {
            AddForegroundMaskMismatches(mismatches, pdfPage, browserPage);
        }

        ILocator textRuns = page.Locator(".pdf-text-run");
        int renderedRunCount = await textRuns.CountAsync();
        if (renderedRunCount != layoutPage.Runs.Count)
        {
            mismatches.Add($"text run count expected {layoutPage.Runs.Count}, actual {renderedRunCount}");
        }

        for (int i = 0; i < Math.Min(renderedRunCount, layoutPage.Runs.Count); i++)
        {
            PdfTextRun run = layoutPage.Runs[i];
            LocatorBoundingBoxResult? runBox = await textRuns.Nth(i).BoundingBoxAsync();
            if (runBox == null)
            {
                mismatches.Add($"text run {i} did not render a bounding box");
                continue;
            }

            float relativeX = (float)(runBox.X - pageBox.X);
            float relativeY = (float)(runBox.Y - pageBox.Y);
            AddMismatchIfOutsideTolerance(mismatches, $"text run {i} left", run.Bounds.X * cssPixelsPerPoint, relativeX, geometryTolerancePx);
            AddMismatchIfOutsideTolerance(mismatches, $"text run {i} top", run.Bounds.Y * cssPixelsPerPoint, relativeY, geometryTolerancePx);
            AddMismatchIfOutsideTolerance(mismatches, $"text run {i} width", run.Bounds.Width * cssPixelsPerPoint, (float)runBox.Width, geometryTolerancePx);
            AddMismatchIfOutsideTolerance(mismatches, $"text run {i} height", run.Bounds.Height * cssPixelsPerPoint, (float)runBox.Height, geometryTolerancePx);
        }

        string renderedText = await pageLocator.InnerTextAsync();
        if (TextCoverage(layout.Text, renderedText) < 0.99f)
        {
            mismatches.Add($"rendered text coverage below 0.99: {TextCoverage(layout.Text, renderedText):0.###}");
        }

        return new BrowserRenderComparison(mismatches, pageScreenshot, pdfPagePng);
    }

    private static BufferedImage DecodePng(byte[] png)
    {
        return RenderingBackend.Current.ImageCodec.Decode(png)
            ?? throw new InvalidOperationException("Unable to decode browser page screenshot PNG.");
    }

    private static void AddForegroundMaskMismatches(
        List<string> mismatches,
        BufferedImage pdfPage,
        BufferedImage browserPage)
    {
        ForegroundShapeStats? stats = ForegroundShapeStats.Create(
            pdfPage,
            browserPage,
            luminanceThreshold: 245,
            dilationRadius: 3);
        if (stats == null)
        {
            mismatches.Add("foreground mask comparison did not find any foreground pixels");
            return;
        }

        if (stats.ForegroundDeltaRatio > 0.45f)
        {
            mismatches.Add($"foreground mask pixel-count delta expected <= 0.45, actual {stats.ForegroundDeltaRatio:0.###}");
        }

        if (stats.PdfMissRatio > 0.25f)
        {
            mismatches.Add($"foreground mask PDF miss ratio expected <= 0.25, actual {stats.PdfMissRatio:0.###}");
        }

        if (stats.BrowserMissRatio > 0.25f)
        {
            mismatches.Add($"foreground mask browser miss ratio expected <= 0.25, actual {stats.BrowserMissRatio:0.###}");
        }
    }

    private static void AddMismatchIfOutsideTolerance(
        List<string> mismatches,
        string name,
        float expected,
        float actual,
        float tolerance)
    {
        if (MathF.Abs(expected - actual) > tolerance)
        {
            mismatches.Add($"{name} expected {expected:0.###}, actual {actual:0.###}, tolerance {tolerance:0.###}");
        }
    }

    private static async Task WriteBrowserMismatchArtifactsAsync(
        PdfHtmlDocument html,
        IPage page,
        string artifactDirectory,
        BrowserRenderComparison comparison)
    {
        if (Directory.Exists(artifactDirectory))
        {
            Directory.Delete(artifactDirectory, recursive: true);
        }

        Directory.CreateDirectory(artifactDirectory);
        html.WriteToDirectory(artifactDirectory);
        if (comparison.PdfPagePng.Length > 0)
        {
            await File.WriteAllBytesAsync(Path.Combine(artifactDirectory, "pdf-page.png"), comparison.PdfPagePng);
        }

        if (comparison.BrowserPagePng.Length > 0)
        {
            await File.WriteAllBytesAsync(Path.Combine(artifactDirectory, "browser-page.png"), comparison.BrowserPagePng);
        }

        await page.ScreenshotAsync(new PageScreenshotOptions
        {
            FullPage = true,
            Path = Path.Combine(artifactDirectory, "viewport.png")
        });
        File.WriteAllLines(Path.Combine(artifactDirectory, "mismatches.txt"), comparison.Mismatches);
        await File.WriteAllTextAsync(Path.Combine(artifactDirectory, "visual-report.html"), VisualReportHtml(comparison.Mismatches));
    }

    private static async Task WriteGeometryMismatchArtifactsAsync(
        PdfHtmlDocument html,
        IPage page,
        string artifactDirectory,
        IReadOnlyList<string> mismatches)
    {
        if (Directory.Exists(artifactDirectory))
        {
            Directory.Delete(artifactDirectory, recursive: true);
        }

        Directory.CreateDirectory(artifactDirectory);
        html.WriteToDirectory(artifactDirectory);
        await page.ScreenshotAsync(new PageScreenshotOptions
        {
            FullPage = true,
            Path = Path.Combine(artifactDirectory, "viewport.png")
        });
        await File.WriteAllLinesAsync(Path.Combine(artifactDirectory, "mismatches.txt"), mismatches);
    }

    private static string VisualReportHtml(IReadOnlyList<string> mismatches)
    {
        StringBuilder report = new();
        report.AppendLine("<!doctype html>");
        report.AppendLine("<html lang=\"en\">");
        report.AppendLine("<head>");
        report.AppendLine("  <meta charset=\"utf-8\" />");
        report.AppendLine("  <title>HTML render mismatch</title>");
        report.AppendLine("  <style>");
        report.AppendLine("    body{font-family:Arial,sans-serif;margin:24px;color:#111827;background:#f9fafb}");
        report.AppendLine("    .images{display:flex;gap:24px;align-items:flex-start;flex-wrap:wrap}");
        report.AppendLine("    figure{margin:0;padding:12px;background:white;border:1px solid #d1d5db}");
        report.AppendLine("    img{max-width:48vw;height:auto;border:1px solid #e5e7eb}");
        report.AppendLine("    code{white-space:pre-wrap}");
        report.AppendLine("  </style>");
        report.AppendLine("</head>");
        report.AppendLine("<body>");
        report.AppendLine("  <h1>HTML render mismatch</h1>");
        report.AppendLine("  <div class=\"images\">");
        report.AppendLine("    <figure><figcaption>PDF render</figcaption><img src=\"pdf-page.png\" alt=\"PDF render\" /></figure>");
        report.AppendLine("    <figure><figcaption>Browser render</figcaption><img src=\"browser-page.png\" alt=\"Browser render\" /></figure>");
        report.AppendLine("  </div>");
        report.AppendLine("  <h2>Mismatches</h2>");
        report.AppendLine("  <code>");
        report.Append(WebUtility.HtmlEncode(string.Join(Environment.NewLine, mismatches)));
        report.AppendLine("</code>");
        report.AppendLine("</body>");
        report.AppendLine("</html>");
        return report.ToString();
    }

    private static string ArtifactDirectory(string testName)
    {
        return Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "../../../../../artifacts/html-render-tests",
            testName));
    }

    private static string FixturePath(string fileName)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
    }

    private static (int Width, int Height) PngDimensions(byte[] png)
    {
        Assert.True(png.Length >= 24);
        Assert.True(BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(0, 4)) == 0x89504E47u);
        return (
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)),
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }

    private static Task<ColumnGridRenderMetrics> ReadColumnGridRenderMetrics(IPage page)
    {
        return page.EvaluateAsync<ColumnGridRenderMetrics>(
            """
            () => {
              const grid = document.querySelector(".pdf-semantic-columns");
              const columns = Array.from(grid.querySelectorAll(":scope > .pdf-semantic-column"));
              const gridBox = grid.getBoundingClientRect();
              const boxes = columns.map(column => column.getBoundingClientRect());
              return {
                columnCount: columns.length,
                gridLeft: gridBox.left,
                gridRight: gridBox.right,
                gridWidth: gridBox.width,
                lefts: boxes.map(box => box.left),
                rights: boxes.map(box => box.right),
                widths: boxes.map(box => box.width)
              };
            }
            """);
    }

    private static void AssertColumnGridGeometry(ColumnGridRenderMetrics metrics)
    {
        Assert.Equal(3, metrics.ColumnCount);
        Assert.Equal(3, metrics.Lefts.Length);
        Assert.Equal(3, metrics.Rights.Length);
        Assert.Equal(3, metrics.Widths.Length);
        for (int index = 0; index < metrics.ColumnCount; index++)
        {
            Assert.True(metrics.Widths[index] > 0);
            Assert.True(metrics.Lefts[index] >= metrics.GridLeft - 0.5);
            Assert.True(metrics.Rights[index] <= metrics.GridRight + 0.5);
            if (index > 0)
            {
                Assert.True(metrics.Lefts[index] > metrics.Lefts[index - 1]);
                Assert.True(metrics.Rights[index - 1] <= metrics.Lefts[index] + 0.5);
            }
        }
    }

    private sealed class ContinuousFlowMetrics
    {
        public int FixedPageCount { get; set; }

        public int MarkerCount { get; set; }

        public double DocumentWidth { get; set; }

        public double FlowWidth { get; set; }

        public double FirstMarkerTop { get; set; }

        public double SecondMarkerTop { get; set; }

        public double IntroductionTop { get; set; }

        public double PageThreeFooterBottom { get; set; }

        public double PageFourMarkerTop { get; set; }

        public double PageThreeFooterCenterOffset { get; set; }

        public double PageSixFooterCenterOffset { get; set; }

        public double ChildRightOverflow { get; set; }
    }

    private sealed class GridRenderMetrics
    {
        public int RowCount { get; set; }

        public int HighlightCount { get; set; }

        public double FirstCellLeft { get; set; }

        public double SecondCellLeft { get; set; }

        public double FirstCellTop { get; set; }

        public double FirstRowStep { get; set; }

        public double FirstHighlightWidth { get; set; }
    }

    private sealed class ColumnGridRenderMetrics
    {
        public int ColumnCount { get; set; }

        public double GridLeft { get; set; }

        public double GridRight { get; set; }

        public double GridWidth { get; set; }

        public double[] Lefts { get; set; } = [];

        public double[] Rights { get; set; } = [];

        public double[] Widths { get; set; } = [];
    }

    private sealed class MixedRegionRenderMetrics
    {
        public double GridHeight { get; set; }

        public double GridLeft { get; set; }

        public double GridRight { get; set; }

        public double LeftRight { get; set; }

        public double RightLeft { get; set; }

        public double FigureLeft { get; set; }

        public double FigureRight { get; set; }

        public double FigureTop { get; set; }

        public double FigureBottom { get; set; }

        public double InstructionLeft { get; set; }

        public double InstructionTop { get; set; }
    }

    private sealed class BrowserRenderComparison
    {
        public BrowserRenderComparison(List<string> mismatches, byte[] browserPagePng, byte[] pdfPagePng)
        {
            Mismatches = mismatches;
            BrowserPagePng = browserPagePng;
            PdfPagePng = pdfPagePng;
        }

        public List<string> Mismatches { get; }

        public byte[] BrowserPagePng { get; }

        public byte[] PdfPagePng { get; }
    }

    private sealed class ForegroundShapeStats
    {
        private ForegroundShapeStats(float foregroundDeltaRatio, float pdfMissRatio, float browserMissRatio)
        {
            ForegroundDeltaRatio = foregroundDeltaRatio;
            PdfMissRatio = pdfMissRatio;
            BrowserMissRatio = browserMissRatio;
        }

        public float ForegroundDeltaRatio { get; }

        public float PdfMissRatio { get; }

        public float BrowserMissRatio { get; }

        public static ForegroundShapeStats? Create(
            BufferedImage pdfPage,
            BufferedImage browserPage,
            int luminanceThreshold,
            int dilationRadius)
        {
            bool[] pdfMask = ForegroundMask(pdfPage, luminanceThreshold);
            bool[] browserMask = ForegroundMask(browserPage, luminanceThreshold);
            int pdfForeground = pdfMask.Count(static foreground => foreground);
            int browserForeground = browserMask.Count(static foreground => foreground);
            int maxForeground = Math.Max(pdfForeground, browserForeground);
            if (maxForeground == 0)
            {
                return null;
            }

            bool[] dilatedPdfMask = DilateMask(pdfMask, pdfPage.Width, pdfPage.Height, dilationRadius);
            bool[] dilatedBrowserMask = DilateMask(browserMask, browserPage.Width, browserPage.Height, dilationRadius);
            int pdfMisses = CountMisses(pdfMask, dilatedBrowserMask);
            int browserMisses = CountMisses(browserMask, dilatedPdfMask);
            return new ForegroundShapeStats(
                MathF.Abs(pdfForeground - browserForeground) / (float)maxForeground,
                pdfMisses / (float)maxForeground,
                browserMisses / (float)maxForeground);
        }

        private static bool[] ForegroundMask(BufferedImage image, int luminanceThreshold)
        {
            bool[] mask = new bool[image.Width * image.Height];
            int index = 0;
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    int argb = image.GetRgb(x, y);
                    int alpha = (argb >> 24) & 0xFF;
                    if (alpha == 0)
                    {
                        index++;
                        continue;
                    }

                    int red = CompositeOnWhite((argb >> 16) & 0xFF, alpha);
                    int green = CompositeOnWhite((argb >> 8) & 0xFF, alpha);
                    int blue = CompositeOnWhite(argb & 0xFF, alpha);
                    int luminance = ((red * 299) + (green * 587) + (blue * 114)) / 1000;
                    mask[index++] = luminance < luminanceThreshold;
                }
            }

            return mask;
        }

        private static int CompositeOnWhite(int channel, int alpha)
        {
            return alpha >= 255 ? channel : ((channel * alpha) + (255 * (255 - alpha))) / 255;
        }

        private static bool[] DilateMask(bool[] mask, int width, int height, int radius)
        {
            if (radius <= 0)
            {
                return (bool[])mask.Clone();
            }

            bool[] dilated = new bool[mask.Length];
            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (!mask[rowOffset + x])
                    {
                        continue;
                    }

                    int minX = Math.Max(0, x - radius);
                    int maxX = Math.Min(width - 1, x + radius);
                    int minY = Math.Max(0, y - radius);
                    int maxY = Math.Min(height - 1, y + radius);
                    for (int yy = minY; yy <= maxY; yy++)
                    {
                        int offset = yy * width;
                        for (int xx = minX; xx <= maxX; xx++)
                        {
                            dilated[offset + xx] = true;
                        }
                    }
                }
            }

            return dilated;
        }

        private static int CountMisses(bool[] source, bool[] target)
        {
            int misses = 0;
            for (int i = 0; i < source.Length; i++)
            {
                if (source[i] && !target[i])
                {
                    misses++;
                }
            }

            return misses;
        }
    }

    private static XDocument ParseHtml(string html)
    {
        string xml = Regex.Replace(html, "<!doctype html>\\s*", "", RegexOptions.IgnoreCase);
        return XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
    }

    private static IEnumerable<XElement> ElementsByClass(XDocument document, string className)
    {
        return document.Descendants()
            .Where(element => HasClass(element, className));
    }

    private static bool HasClass(XElement element, string className)
    {
        return (element.Attribute("class")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [])
            .Contains(className, StringComparer.Ordinal);
    }

    private static void AssertVisuallyHiddenAdditionalBacklinks(XElement footnote, int expectedCount)
    {
        XElement additionalBacklinks = Assert.Single(footnote.Descendants(), element =>
            HasClass(element, "pdf-semantic-footnote-backrefs"));
        XElement[] links = additionalBacklinks.Elements("a").ToArray();
        Assert.Equal(expectedCount, links.Length);
        Assert.All(links, link => Assert.True(HasClass(link, "pdf-semantic-footnote-backref")));
    }

    private static Dictionary<string, string> ParseStyle(string style)
    {
        return style.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split(':', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(
                parts => parts[0].Trim(),
                parts => parts[1].Trim(),
                StringComparer.OrdinalIgnoreCase);
    }

    private static PdfLayoutRectangle RectangleFromStyle(Dictionary<string, string> style)
    {
        return new PdfLayoutRectangle(
            ParsePoints(style["left"]),
            ParsePoints(style["top"]),
            ParsePoints(style["width"]),
            ParsePoints(style["height"]));
    }

    private static float ParsePoints(string value)
    {
        Assert.EndsWith("pt", value);
        return float.Parse(value[..^2], CultureInfo.InvariantCulture);
    }

    private static float ParsePercent(string value)
    {
        Assert.EndsWith("%", value);
        return float.Parse(value[..^1], CultureInfo.InvariantCulture);
    }

    private static void AssertClose(float expected, float actual)
    {
        Assert.InRange(actual, expected - 0.01f, expected + 0.01f);
    }

    private static void AssertWithin(float tolerance, float expected, float actual)
    {
        Assert.InRange(actual, expected - tolerance, expected + tolerance);
    }

    private static float TextCoverage(string expected, string actual)
    {
        Dictionary<string, int> expectedCounts = TokenCounts(expected);
        Dictionary<string, int> actualCounts = TokenCounts(actual);
        int total = expectedCounts.Values.Sum();
        int matched = expectedCounts.Sum(pair => Math.Min(pair.Value, actualCounts.GetValueOrDefault(pair.Key)));
        return total == 0 ? 1 : matched / (float)total;
    }

    private static Dictionary<string, int> TokenCounts(string value)
    {
        Dictionary<string, int> counts = new(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Regex.Matches(value, "\\w+|[^\\w\\s]"))
        {
            counts[match.Value] = counts.GetValueOrDefault(match.Value) + 1;
        }

        return counts;
    }

    private static float ForegroundIntersectionOverUnion(
        IReadOnlyList<PdfLayoutRectangle> expected,
        IReadOnlyList<PdfLayoutRectangle> actual)
    {
        if (expected.Count == 0 && actual.Count == 0)
        {
            return 1;
        }

        float intersection = 0;
        for (int i = 0; i < Math.Min(expected.Count, actual.Count); i++)
        {
            intersection += IntersectionArea(expected[i], actual[i]);
        }

        float expectedArea = expected.Sum(Area);
        float actualArea = actual.Sum(Area);
        float union = expectedArea + actualArea - intersection;
        return union <= 0 ? 0 : intersection / union;
    }

    private static float IntersectionArea(PdfLayoutRectangle first, PdfLayoutRectangle second)
    {
        float left = MathF.Max(first.X, second.X);
        float top = MathF.Max(first.Y, second.Y);
        float right = MathF.Min(first.Right, second.Right);
        float bottom = MathF.Min(first.Bottom, second.Bottom);
        return MathF.Max(0, right - left) * MathF.Max(0, bottom - top);
    }

    private static float Area(PdfLayoutRectangle rectangle)
    {
        return MathF.Max(0, rectangle.Width) * MathF.Max(0, rectangle.Height);
    }

    private static IEnumerable<string> BrokenLocalReferences(string htmlPath)
    {
        string html = File.ReadAllText(htmlPath);
        foreach (Match match in Regex.Matches(html, "(?:href|src)=\"(?<reference>[^\"]+)\""))
        {
            string reference = match.Groups["reference"].Value;
            if (reference.Contains(":", StringComparison.Ordinal) || reference.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            string resolved = Path.Combine(Path.GetDirectoryName(htmlPath)!, reference.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(resolved))
            {
                yield return reference;
            }
        }
    }

    private static PdfTextRun CreateRun(
        string text,
        string fontName,
        float fontSize,
        PdfLayoutRectangle bounds,
        PdfLayoutColor color)
    {
        PdfTextGlyph glyph = new(text, fontName, fontSize, 0f, bounds, color);
        return new PdfTextRun(text, fontName, fontSize, 0f, bounds, color, [glyph]);
    }

    private static PdfLayoutDocument CreateScientificFrontMatterLayoutFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine("Reusable Scientific Front Matter", 106f, 70f, 400f, 18f, "Times-Bold"),
            CreateScientificFixtureLine("Ada Lovelace and Emmy Noether", 181f, 112f, 250f),
            CreateScientificFixtureLine("†", 80f, 138f, 8f, 8f, "Symbol"),
            CreateScientificFixtureLine("Department of Applied Mathematics, Example University", 92f, 138f, 428f),
            CreateScientificFixtureLine("‡", 110f, 152f, 8f, 8f, "Symbol"),
            CreateScientificFixtureLine("Center for Computational Science, Example City", 122f, 152f, 368f),
            CreateScientificFixtureLine("§", 142f, 166f, 8f, 8f, "Symbol"),
            CreateScientificFixtureLine("Institute for Scientific Computing", 154f, 166f, 316f),
            CreateScientificFixtureLine("September 2008", 256f, 196f, 100f),
            CreateScientificFixtureLine("WWW home page: https://example.edu/research", 126f, 220f, 360f, 9f),
            CreateScientificFixtureLine("Abstract. This study introduces a reusable semantic grouping strategy for papers.", 108f, 260f, 396f),
            CreateScientificFixtureLine("It preserves source rows while keeping the abstract body in normal document flow.", 108f, 273f, 396f),
            CreateScientificFixtureLine("The strategy uses layout evidence instead of document-specific titles or names.", 108f, 286f, 396f),
            CreateScientificFixtureLine("A narrow quotation remains", 206f, 330f, 200f),
            CreateScientificFixtureLine("intentionally narrow.", 218f, 343f, 176f),
            CreateScientificFixtureLine("1 Introduction", 72f, 380f, 110f, 13f, "Times-Bold")
        ];
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            [],
            [],
            [],
            [],
            [],
            [],
            []);
        return new PdfLayoutDocument([page], []);
    }

    private static PdfLayoutDocument CreateRichListLayoutFixture()
    {
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        List<PdfTextRun> richRuns = [];
        float x = 72f;
        void AddRun(string text, string fontName, float fontSize = 12f, float yOffset = 0f)
        {
            float width = MathF.Max(4f, text.Length * fontSize * 0.48f);
            PdfLayoutRectangle bounds = new(x, 120f + yOffset, width, fontSize * 0.75f);
            PdfTextGlyph glyph = new(text, fontName, fontSize, 0f, bounds, color);
            richRuns.Add(new PdfTextRun(text, fontName, fontSize, 0f, bounds, color, [glyph]));
            x += width;
        }

        AddRun("• ", "Symbol");
        AddRun("Bold", "Times-Bold");
        AddRun(" and ", "Times-Roman");
        AddRun("italic", "Times-Italic");
        AddRun(" H", "Times-Roman");
        AddRun("2", "Times-Roman", 7f, 4f);
        AddRun("O x", "Times-Roman");
        AddRun("3", "Times-Roman", 7f, -4f);
        AddRun(" visit https://example.com/list note ", "Times-Roman");
        AddRun("*", "Times-Roman", 7f, -4f);
        float richTop = richRuns.Min(static run => run.Bounds.Y);
        float richBottom = richRuns.Max(static run => run.Bounds.Bottom);
        PdfTextLine richItem = new(
            string.Concat(richRuns.Select(static run => run.Text)),
            new PdfLayoutRectangle(72f, richTop, x - 72f, richBottom - richTop),
            richRuns);

        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine("Opening body line establishes normal prose.", 72f, 72f, 260f, 12f),
            CreateScientificFixtureLine("A second line establishes vertical rhythm.", 72f, 84f, 280f, 12f),
            CreateScientificFixtureLine("A third line keeps the page in continuous semantic flow.", 72f, 96f, 300f, 12f),
            richItem,
            CreateScientificFixtureLine("• Plain second item", 72f, 140f, 160f, 12f),
            CreateScientificFixtureLine("*", 72f, 620f, 6f, 8f, "Symbol"),
            CreateScientificFixtureLine("Rich list footnote body.", 84f, 636f, 150f, 8f)
        ];
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            lines.Select(line => new PdfTextBlock(line.Text, line.Bounds, [line])).ToArray(),
            [],
            [],
            [],
            [],
            [],
            []);
        return new PdfLayoutDocument([page], []);
    }

    private static PdfLayoutDocument CreateCrossPageFootnoteLayoutFixture()
    {
        List<PdfTextLine> firstPage =
        [
            CreateScientificFixtureLine("Opening prose cites note * and repeats *.", 72f, 72f, 280f, 12f),
            CreateScientificFixtureLine("A second body line establishes ordinary page rhythm.", 72f, 86f, 320f, 12f),
            CreateScientificFixtureLine("The discussion continues with enough source lines for normal flow.", 72f, 104f, 390f, 12f),
            CreateScientificFixtureLine("Each line remains part of the same uncomplicated prose column.", 72f, 118f, 370f, 12f),
            CreateScientificFixtureLine("Semantic extraction can therefore retain the native reading order.", 72f, 136f, 390f, 12f),
            CreateScientificFixtureLine("No tables, grids, or side-by-side regions occur on this page.", 72f, 150f, 360f, 12f),
            CreateScientificFixtureLine("The remaining prose fills an ordinary single-column document.", 72f, 168f, 370f, 12f),
            CreateScientificFixtureLine("Another complete sentence keeps the fixture representative.", 72f, 182f, 350f, 12f),
            CreateScientificFixtureLine("The final body sentence appears well before the bottom note.", 72f, 200f, 360f, 12f),
            CreateScientificFixtureLine("*", 72f, 620f, 6f, 8f, "Symbol"),
            CreateScientificFixtureLine("A note starts near the page boundary and", 84f, 620f, 230f, 8f)
        ];
        List<PdfTextLine> secondPage =
        [
            CreateScientificFixtureLine("continues on the next page.", 72f, 72f, 170f, 8f),
            CreateScientificFixtureLine("Ordinary body prose resumes after the continued note.", 72f, 132f, 330f, 12f),
            CreateScientificFixtureLine("The second page also follows a simple single-column reading order.", 72f, 146f, 390f, 12f),
            CreateScientificFixtureLine("Its source lines are intentionally ordinary prose content.", 72f, 164f, 330f, 12f),
            CreateScientificFixtureLine("There are no geometric structures requiring special handling.", 72f, 178f, 350f, 12f),
            CreateScientificFixtureLine("Additional sentences keep the page on the semantic flow path.", 72f, 196f, 360f, 12f),
            CreateScientificFixtureLine("The note continuation remains the first meaningful element.", 72f, 210f, 350f, 12f),
            CreateScientificFixtureLine("Later body content remains separate from that note item.", 72f, 228f, 330f, 12f),
            CreateScientificFixtureLine("The final sentence completes the focused regression fixture.", 72f, 242f, 350f, 12f)
        ];
        return CreateDefinitionLayoutDocument([firstPage, secondPage]);
    }

    private static PdfLayoutDocument CreateDocumentIndexLayoutFixture(
        bool includeImages,
        bool includeUnrelatedImage = false)
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("Table of Contents", 72f, 72f, 220f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("1. Introduction ........................ 1", 72f, 104f, 468f, 11f),
            CreateScientificFixtureLine("1.1. Scope .............................. 2", 96f, 120f, 444f, 11f),
            CreateScientificFixtureLine("Appendix A. Controls .................. A-1", 72f, 456f, 468f, 11f),
            CreateScientificFixtureLine("A.1. Exceptions ....................... A-2", 96f, 472f, 444f, 11f)
        ];
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutImage[] images = includeImages
            ? Enumerable.Range(0, 42)
                .Select(index => new PdfLayoutImage(
                    index,
                    $"index-row-asset-{index}",
                    PdfLayoutImageKind.XObject,
                    new PdfLayoutRectangle(
                        index % 2 == 0 ? 80f : 112f,
                        180f + index / 2 * 12f,
                        index % 2 == 0 ? 20f : 400f,
                        8f),
                    new PdfLayoutTransform(
                        index % 2 == 0 ? 20f : 400f,
                        0f,
                        0f,
                        8f,
                        index % 2 == 0 ? 80f : 112f,
                        180f + index / 2 * 12f),
                    index % 2 == 0 ? 20 : 400,
                    8,
                    8,
                    "DeviceRGB",
                    false,
                    null))
                .ToArray()
            : includeUnrelatedImage
                ?
                [
                    new PdfLayoutImage(
                        0,
                        "index-page-logo",
                        PdfLayoutImageKind.XObject,
                        new PdfLayoutRectangle(500f, 24f, 64f, 24f),
                        new PdfLayoutTransform(64f, 0f, 0f, 24f, 500f, 24f),
                        64,
                        24,
                        8,
                        "DeviceRGB",
                        false,
                        null)
                ]
                : [];
        PdfLayoutLink[] links =
        [
            CreateDocumentIndexLayoutLink(0, 100f, 2),
            CreateDocumentIndexLayoutLink(1, 116f, 2),
            CreateDocumentIndexLayoutLink(2, 452f, 2),
            CreateDocumentIndexLayoutLink(3, 468f, 2),
            .. (includeImages
                ? Enumerable.Range(0, 21)
                    .Select(index => CreateDocumentIndexLayoutLink(4 + index, 178f + index * 12f, 2))
                : Enumerable.Empty<PdfLayoutLink>())
        ];
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage indexPage = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            [],
            images,
            [],
            [],
            links,
            []);
        PdfLayoutPage destinationPage = new(
            2,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            []);
        PdfLayoutImageAsset[] imageAssets = images
            .Select(image => new PdfLayoutImageAsset(
                image.AssetId,
                $"assets/images/{image.AssetId}.png",
                "image/png",
                [137, 80, 78, 71]))
            .ToArray();
        return new PdfLayoutDocument([indexPage, destinationPage], imageAssets, []);
    }

    private static PdfLayoutDocument CreateBibliographyLayoutFixture()
    {
        PdfTextLine citation = CreateBibliographyStyledLine(
            72f,
            72f,
            ("Prior work ", "Times-Roman"),
            ("[3]", "Times-Roman"),
            (" establishes the baseline.", "Times-Roman"));
        PdfTextLine secondCitation = CreateBibliographyStyledLine(
            72f,
            88f,
            ("A later comparison ", "Times-Roman"),
            ("[5]", "Times-Roman"),
            (" confirms it.", "Times-Roman"));
        PdfLayoutPage firstPage = CreateBibliographyLayoutPage(
            1,
            [
                CreateScientificFixtureLine("Opening scientific prose establishes the body font.", 72f, 40f, 340f),
                CreateScientificFixtureLine("A second line establishes ordinary paragraph rhythm.", 72f, 56f, 340f),
                citation,
                secondCitation
            ],
            [
                new PdfLayoutLink(
                    0,
                    citation.Runs[1].Bounds,
                    PdfLayoutLinkKind.Destination,
                    null,
                    "cite.Lovelace2020",
                    null,
                    []),
                new PdfLayoutLink(
                    1,
                    secondCitation.Runs[1].Bounds,
                    PdfLayoutLinkKind.Destination,
                    null,
                    "cite.Noether2022",
                    null,
                    [])
            ]);
        PdfLayoutPage secondPage = CreateBibliographyLayoutPage(
            2,
            [
                CreateScientificFixtureLine("References", 72f, 52f, 100f, 14f, "Times-Bold"),
                CreateBibliographyStyledLine(
                    72f,
                    86f,
                    ("[3] Lovelace, A. (2020). ", "Times-Roman"),
                    ("Analytical Engines", "Times-Italic"),
                    (". https://doi.org/10.1000/first", "Times-Roman")),
                CreateScientificFixtureLine("The discussion continues to the bottom of this source page", 88f, 100f, 360f)
            ]);
        PdfLayoutPage thirdPage = CreateBibliographyLayoutPage(
            3,
            [
                CreateScientificFixtureLine("and is continued on the next source page.", 88f, 52f, 300f),
                CreateBibliographyStyledLine(
                    72f,
                    106f,
                    ("[5] ", "Times-Roman"),
                    ("Noether, E.", "Times-Italic"),
                    (" (2022). Symmetry in modern physics.", "Times-Roman"))
            ]);
        return new PdfLayoutDocument([firstPage, secondPage, thirdPage], []);
    }

    private static PdfLayoutDocument CreateSemanticTableCaptionLayoutFixture()
    {
        PdfTextLine caption = CreateBibliographyStyledLine(
            126f,
            124f,
            ("Table 7: ", "Times-Roman"),
            ("Linked benchmark", "Times-Bold"),
            (" details.", "Times-Roman"));
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("2 Results", 72f, 52f, 100f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("Opening prose establishes the ordinary body font.", 72f, 80f, 320f),
            CreateScientificFixtureLine("A second line establishes normal source rhythm.", 72f, 94f, 310f),
            caption,
            CreateSemanticTableRowLine(152f,
                ("Cohort", 96f, 100f),
                ("Baseline", 260f, 74f),
                ("Outcome", 382f, 78f)),
            CreateSemanticTableRowLine(166f,
                ("Alpha", 96f, 100f),
                ("10", 260f, 74f),
                ("12", 382f, 78f)),
            CreateSemanticTableRowLine(180f,
                ("Beta", 96f, 100f),
                ("14", 260f, 74f),
                ("18", 382f, 78f)),
            CreateSemanticTableRowLine(194f,
                ("Gamma", 96f, 100f),
                ("21", 260f, 74f),
                ("25", 382f, 78f)),
            CreateScientificFixtureLine("Closing prose remains outside the detected table.", 72f, 240f, 300f)
        ];
        PdfLayoutPage page = CreateBibliographyLayoutPage(
            1,
            lines,
            [
                new PdfLayoutLink(
                    0,
                    caption.Runs[1].Bounds,
                    PdfLayoutLinkKind.Uri,
                    "https://example.test/benchmark",
                    null,
                    null,
                    [])
            ]);
        return new PdfLayoutDocument([page], []);
    }

    private static PdfLayoutDocument CreateSemanticTableCaptionAlignmentLayoutFixture()
    {
        return new PdfLayoutDocument(
            [
                CreateSemanticTableCaptionAlignmentPage(1, 7, 96f, 96f),
                CreateSemanticTableCaptionAlignmentPage(2, 8, 128f, 188f),
                CreateSemanticTableCaptionAlignmentPage(3, 9, 160f, 280f)
            ],
            []);
    }

    private static PdfLayoutPage CreateSemanticTableCaptionAlignmentPage(
        int pageNumber,
        int tableNumber,
        float firstLineX,
        float secondLineX)
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine($"{pageNumber} Results", 72f, 52f, 100f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("Opening prose establishes the ordinary body font.", 72f, 80f, 320f),
            CreateScientificFixtureLine("A second line establishes normal source rhythm.", 72f, 94f, 310f),
            CreateScientificFixtureLine($"Table {tableNumber}: Wrapped caption alignment", firstLineX, 112f, 300f),
            CreateScientificFixtureLine("continues on a second source line.", secondLineX, 124f, 180f),
            CreateSemanticTableRowLine(152f,
                ("Cohort", 96f, 100f),
                ("Baseline", 260f, 74f),
                ("Outcome", 382f, 78f)),
            CreateSemanticTableRowLine(166f,
                ("Alpha", 96f, 100f),
                ("10", 260f, 74f),
                ("12", 382f, 78f)),
            CreateSemanticTableRowLine(180f,
                ("Beta", 96f, 100f),
                ("14", 260f, 74f),
                ("18", 382f, 78f)),
            CreateSemanticTableRowLine(194f,
                ("Gamma", 96f, 100f),
                ("21", 260f, 74f),
                ("25", 382f, 78f)),
            CreateScientificFixtureLine("Closing prose remains outside the detected table.", 72f, 240f, 300f)
        ];
        return CreateBibliographyLayoutPage(pageNumber, lines);
    }

    private static PdfTextLine CreateSemanticTableRowLine(
        float y,
        params (string Text, float X, float Width)[] cells)
    {
        PdfTextRun[] runs = cells
            .Select(cell => CreateScientificFixtureLine(cell.Text, cell.X, y, cell.Width).Runs.Single())
            .ToArray();
        float left = runs.Min(static run => run.Bounds.X);
        float top = runs.Min(static run => run.Bounds.Y);
        float right = runs.Max(static run => run.Bounds.Right);
        float bottom = runs.Max(static run => run.Bounds.Bottom);
        return new PdfTextLine(
            string.Join(' ', cells.Select(static cell => cell.Text)),
            new PdfLayoutRectangle(left, top, right - left, bottom - top),
            runs);
    }

    private static PdfLayoutDocument CreateFilledSemanticTableLayoutFixture()
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("2 Results", 72f, 52f, 100f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("Opening prose establishes the ordinary body font.", 72f, 80f, 320f),
            CreateScientificFixtureLine("A second line establishes normal source rhythm.", 72f, 94f, 310f),
            CreateScientificFixtureLine("Table 1: Security Requirement Families", 184f, 124f, 220f, 10f, "Times-Bold"),
            CreateSemanticBoldTableRowLine(152f,
                ("Access Control", 78f, 120f),
                ("Maintenance", 238f, 100f),
                ("Assessment", 378f, 110f)),
            CreateSemanticBoldTableRowLine(166f,
                ("Awareness", 78f, 120f),
                ("Media Protection", 238f, 100f),
                ("Communications", 378f, 110f)),
            CreateSemanticBoldTableRowLine(180f,
                ("Audit", 78f, 120f),
                ("Risk Assessment", 238f, 100f),
                ("Integrity", 378f, 110f)),
            CreateSemanticBoldTableRowLine(194f,
                ("Configuration", 78f, 120f),
                ("", 238f, 100f),
                ("Planning", 378f, 110f)),
            CreateScientificFixtureLine("Closing prose follows the table in natural reading order.", 72f, 230f, 330f)
        ];
        List<PdfLayoutPath> paths = [];
        PdfLayoutColor blue = new(0.85f, 0.89f, 0.95f, 1f, "DeviceRGB");
        PdfLayoutColor gray = new(0.85f, 0.85f, 0.85f, 1f, "DeviceGray");
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceGray");
        float[] columns = [72f, 228f, 364f, 540f];
        float[] rows = [148f, 162f, 176f, 190f, 204f];
        int pathIndex = 0;
        for (int row = 0; row < rows.Length - 1; row++)
        {
            for (int column = 0; column < columns.Length - 1; column++)
            {
                paths.Add(CreateFilledRectanglePath(
                    pathIndex++,
                    new PdfLayoutRectangle(
                        columns[column],
                        rows[row],
                        columns[column + 1] - columns[column],
                        rows[row + 1] - rows[row]),
                    row == 3 && column == 1 ? gray : blue));
            }

            for (int column = 0; column < columns.Length; column++)
            {
                paths.Add(CreateFilledRectanglePath(
                    pathIndex++,
                    new PdfLayoutRectangle(columns[column] - 0.25f, rows[row], 0.5f, 14f),
                    black));
            }
        }

        foreach (float row in rows)
        {
            paths.Add(CreateFilledRectanglePath(
                pathIndex++,
                new PdfLayoutRectangle(columns[0], row - 0.25f, columns[^1] - columns[0], 0.5f),
                black));
        }

        return CreateSemanticHtmlFixture(lines, paths);
    }

    private static PdfTextLine CreateSemanticBoldTableRowLine(
        float y,
        params (string Text, float X, float Width)[] cells)
    {
        PdfTextRun[] runs = cells
            .Select(cell => CreateScientificFixtureLine(
                cell.Text,
                cell.X,
                y,
                cell.Width,
                10f,
                "Times-Bold").Runs.Single())
            .ToArray();
        return new PdfTextLine(
            string.Join(' ', cells.Select(static cell => cell.Text)),
            new PdfLayoutRectangle(
                runs.Min(static run => run.Bounds.X),
                runs.Min(static run => run.Bounds.Y),
                runs.Max(static run => run.Bounds.Right) - runs.Min(static run => run.Bounds.X),
                runs.Max(static run => run.Bounds.Bottom) - runs.Min(static run => run.Bounds.Y)),
            runs);
    }

    private static PdfLayoutDocument CreateWideHorizontalRuleTableLayoutFixture()
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("Technical datasheet", 420f, 20f, 110f),
            CreateScientificFixtureLine("Opening prose establishes the ordinary body font.", 72f, 72f, 320f),
            CreateScientificFixtureLine("Table 1: Release History", 244f, 108f, 108f),
            CreateSemanticBoldTableRowLine(136f,
                ("Release", 112f, 36f),
                ("Date", 158f, 24f),
                ("Description", 220f, 56f)),
            CreateSemanticTableRowLine(156f,
                ("1", 112f, 8f),
                ("21/06/2019", 158f, 52f),
                ("First release", 220f, 56f)),
            CreateSemanticTableRowLine(176f,
                ("1.1", 112f, 16f),
                ("12/03/2024", 158f, 52f),
                ("Updated obsolescence statement and electrical specification", 220f, 262f)),
            CreateScientificFixtureLine("Closing prose remains outside the ruled table.", 72f, 216f, 320f)
        ];
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceGray");
        PdfLayoutPath[] paths = new[] { 130f, 150f, 170f, 190f }
            .Select((y, index) => CreateSemanticRulePath(index, 106f, y, 487f, y, 0.5f, black))
            .ToArray();
        return CreateSemanticHtmlFixture(lines, paths);
    }

    private static PdfLayoutDocument CreateSemanticInvoiceFormLayoutFixture()
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("Invoice", 328f, 90f, 44f, 12f, "Times-Bold"),
            CreateScientificFixtureLine("CUSTOMER NAME", 42f, 104f, 156f),
            CreateScientificFixtureLine("STREET 79", 42f, 118f, 96f),
            CreateScientificFixtureLine("Invoice number:", 328f, 118f, 74f),
            CreateScientificFixtureLine("25883847", 522f, 118f, 44f),
            CreateScientificFixtureLine("5221 CITY", 42f, 132f, 72f),
            CreateScientificFixtureLine("Customer number:", 328f, 132f, 82f),
            CreateScientificFixtureLine("26568", 539f, 132f, 27f),
            CreateScientificFixtureLine("Invoice date:", 328f, 146f, 58f),
            CreateScientificFixtureLine("01.06.2026", 516f, 146f, 50f),
            CreateScientificFixtureLine("Due date:", 328f, 160f, 50f),
            CreateScientificFixtureLine("13.06.2026", 516f, 160f, 50f),
            CreateScientificFixtureLine("Account:", 328f, 174f, 46f),
            CreateScientificFixtureLine("42131293032", 505f, 174f, 61f),
            CreateScientificFixtureLine("Summary", 42f, 246f, 70f, 12f, "Times-Bold"),
            .. Enumerable.Range(0, 8).Select(index => CreateScientificFixtureLine(
                $"Following semantic invoice prose line {index + 1:00} remains ordinary content.",
                42f,
                274f + index * 16f,
                340f))
        ];
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceGray");
        return CreateSemanticHtmlFixture(
            lines,
            [CreateSemanticRulePath(0, 328f, 101f, 567f, 101f, 0.5f, black)]);
    }

    private static PdfLayoutPath CreateFilledRectanglePath(
        int index,
        PdfLayoutRectangle bounds,
        PdfLayoutColor color)
    {
        return new PdfLayoutPath(
            index,
            [
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, bounds.X, bounds.Y, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.Right, bounds.Y, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.Right, bounds.Bottom, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.X, bounds.Bottom, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
            ],
            bounds,
            color,
            null,
            1);
    }

    private static PdfLayoutDocument CreateInlineSemanticLayoutFixture()
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("Published: March 14, 2024", 72f, 20f, 190f, 10f),
            CreateScientificFixtureLine("Updated: 03/04/2024", 310f, 20f, 150f, 10f),
            CreateScientificFixtureLine("Opening body text establishes the ordinary font size.", 72f, 72f, 340f, 12f),
            CreateScientificFixtureLine("A second body line establishes normal document rhythm.", 72f, 88f, 340f, 12f),
            CreateScientificFixtureLine("World Health Organization (WHO) issued guidance.", 72f, 126f, 340f, 12f),
            CreateScientificFixtureLine("NASA issued separate guidance without an expansion.", 72f, 144f, 330f, 12f),
            CreateScientificFixtureLine("2024-04-05 - Public consultation opened.", 72f, 180f, 280f, 12f),
            CreateBibliographyStyledLine(
                72f,
                216f,
                ("Figure 1. Adapted from ", "Times-Roman"),
                ("The Design of Everyday Things", "Times-Italic"),
                (".", "Times-Roman")),
            CreateBibliographyStyledLine(
                72f,
                246f,
                ("This is ", "Times-Roman"),
                ("important emphasis", "Times-Italic"),
                (" in ordinary prose.", "Times-Roman")),
            CreateScientificFixtureLine("Ordinary smaller text is not ancillary.", 72f, 700f, 220f, 8f),
            CreateScientificFixtureLine("Copyright 2026 Example. All rights reserved.", 72f, 744f, 270f, 8f)
        ];
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            lines.Select(line => new PdfTextBlock(line.Text, line.Bounds, [line])).ToArray(),
            [],
            [],
            [],
            [],
            []);
        return new PdfLayoutDocument([page], []);
    }

    private static PdfLayoutPage CreateBibliographyLayoutPage(
        int pageNumber,
        IReadOnlyList<PdfTextLine> lines,
        IReadOnlyList<PdfLayoutLink>? links = null)
    {
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        return new PdfLayoutPage(
            pageNumber,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            [],
            [],
            [],
            [],
            links ?? [],
            []);
    }

    private static PdfTextLine CreateBibliographyStyledLine(
        float x,
        float y,
        params (string Text, string FontName)[] segments)
    {
        const float fontSize = 10f;
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        List<PdfTextRun> runs = [];
        float segmentX = x;
        foreach ((string text, string fontName) in segments)
        {
            float width = MathF.Max(4f, text.Length * 5f);
            PdfLayoutRectangle bounds = new(segmentX, y, width, fontSize * 0.75f);
            PdfTextGlyph glyph = new(text, fontName, fontSize, 0f, bounds, color);
            runs.Add(new PdfTextRun(text, fontName, fontSize, 0f, bounds, color, [glyph]));
            segmentX += width;
        }

        return new PdfTextLine(
            string.Concat(segments.Select(static segment => segment.Text)),
            new PdfLayoutRectangle(x, y, segmentX - x, fontSize * 0.75f),
            runs);
    }

    private static PdfLayoutLink CreateDocumentIndexLayoutLink(int index, float y, int destinationPageNumber)
    {
        return new PdfLayoutLink(
            index,
            new PdfLayoutRectangle(68f, y, 476f, 14f),
            PdfLayoutLinkKind.Destination,
            null,
            $"page:{destinationPageNumber}",
            destinationPageNumber,
            []);
    }

    private static PdfTextLine CreateScientificFixtureLine(
        string text,
        float x,
        float y,
        float width,
        float fontSize = 10f,
        string fontName = "Times-Roman")
    {
        PdfLayoutRectangle bounds = new(x, y, width, fontSize * 0.75f);
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        PdfTextGlyph glyph = new(text, fontName, fontSize, 0f, bounds, color);
        PdfTextRun run = new(text, fontName, fontSize, 0f, bounds, color, [glyph]);
        return new PdfTextLine(text, bounds, [run]);
    }

    private static PdfTextLine CreateColoredScientificFixtureLine(
        string text,
        float x,
        float y,
        float width,
        PdfLayoutColor color,
        float fontSize = 10f,
        string fontName = "Times-Roman")
    {
        PdfLayoutRectangle bounds = new(x, y, width, fontSize * 0.75f);
        PdfTextGlyph glyph = new(text, fontName, fontSize, 0f, bounds, color);
        PdfTextRun run = new(text, fontName, fontSize, 0f, bounds, color, [glyph]);
        return new PdfTextLine(text, bounds, [run]);
    }

    private static PdfLayoutDocument CreateSeparatedDensePathClusterLayoutFixture()
    {
        PdfTextLine[] lines = Enumerable.Range(0, 10)
            .Select(index => CreateScientificFixtureLine(
                $"Ordinary semantic flow line {index + 1:00} remains readable.",
                250f,
                72f + index * 18f,
                280f))
            .ToArray();
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutColor fill = new(0.2f, 0.4f, 0.7f, 1f, "DeviceRGB");
        PdfLayoutPath[] paths = Enumerable.Range(0, 16)
            .Select(index =>
            {
                int clusterIndex = index / 8;
                int itemIndex = index % 8;
                PdfLayoutRectangle bounds = new(
                    72f + itemIndex % 4 * 36f,
                    250f + clusterIndex * 250f + itemIndex / 4 * 24f,
                    24f,
                    16f);
                return new PdfLayoutPath(index, [], bounds, fill, null, fillRule: 1);
            })
            .ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            [],
            [],
            paths,
            [],
            [],
            []);
        return new PdfLayoutDocument([page], []);
    }

    private static PdfTextLine CreateMonospacedSemanticFixtureLine(
        string text,
        float x,
        float y,
        float characterPitch = 6f)
    {
        const float fontSize = 10f;
        const string fontName = "Courier";
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        PdfTextGlyph[] glyphs = text
            .Select((character, index) => (character, index))
            .Where(static item => !char.IsWhiteSpace(item.character))
            .Select(item => new PdfTextGlyph(
                item.character.ToString(),
                fontName,
                fontSize,
                0f,
                new PdfLayoutRectangle(x + item.index * characterPitch, y, characterPitch, fontSize * 0.75f),
                color))
            .ToArray();
        PdfLayoutRectangle bounds = new(x, y, text.Length * characterPitch, fontSize * 0.75f);
        PdfTextRun run = new(text, fontName, fontSize, 0f, bounds, color, glyphs);
        return new PdfTextLine(text, bounds, [run]);
    }

    private static PdfTextLine[] CreateSemanticCodeFixtureLines()
    {
        return
        [
            CreateScientificFixtureLine("Opening prose establishes the ordinary body font and line rhythm.", 72f, 72f, 410f),
            CreateScientificFixtureLine("A second prose line completes the surrounding paragraph.", 72f, 84f, 340f),
            CreateMonospacedSemanticFixtureLine("LOAD  R0, [R1]", 96f, 124f),
            CreateMonospacedSemanticFixtureLine("STORE R0, [R2]", 96f, 136f),
            CreateMonospacedSemanticFixtureLine("  ADD R0, #1", 96f, 148f),
            CreateInlineCodeSemanticFixtureLine("Use the ", "gpio_set()", " helper to configure the pin.", 72f, 184f),
            CreateScientificFixtureLine("Ordinary prose continues after the listing in normal document flow.", 72f, 208f, 390f),
            CreateScientificFixtureLine("Another body line keeps the page outside sparse-content fallback.", 72f, 220f, 380f),
            CreateScientificFixtureLine("The final sentence closes the surrounding technical discussion.", 72f, 232f, 370f)
        ];
    }

    private static PdfTextLine CreateInlineCodeSemanticFixtureLine(
        string prefix,
        string code,
        string suffix,
        float x,
        float y)
    {
        PdfTextRun prefixRun = CreatePositionedSemanticFixtureRun(prefix, "Times-Roman", x, y, 5f);
        PdfTextRun codeRun = CreatePositionedSemanticFixtureRun(code, "Courier", prefixRun.Bounds.Right, y, 6f);
        PdfTextRun suffixRun = CreatePositionedSemanticFixtureRun(suffix, "Times-Roman", codeRun.Bounds.Right, y, 5f);
        PdfTextRun[] runs = [prefixRun, codeRun, suffixRun];
        return new PdfTextLine(
            prefix + code + suffix,
            new PdfLayoutRectangle(x, y, suffixRun.Bounds.Right - x, suffixRun.Bounds.Height),
            runs);
    }

    private static PdfTextRun CreatePositionedSemanticFixtureRun(
        string text,
        string fontName,
        float x,
        float y,
        float characterPitch)
    {
        const float fontSize = 10f;
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        PdfTextGlyph[] glyphs = text
            .Select((character, index) => new PdfTextGlyph(
                character.ToString(),
                fontName,
                fontSize,
                0f,
                new PdfLayoutRectangle(x + index * characterPitch, y, characterPitch, fontSize * 0.75f),
                color))
            .ToArray();
        PdfLayoutRectangle bounds = new(x, y, text.Length * characterPitch, fontSize * 0.75f);
        return new PdfTextRun(text, fontName, fontSize, 0f, bounds, color, glyphs);
    }

    private static PdfLayoutDocument CreateDefinitionListLayoutFixture(bool columns)
    {
        List<PdfTextLine> lines =
        [
            CreateDefinitionFixtureLine("Opening context establishes ordinary body text for semantic inference.", 72f, 72f, 410f),
            CreateDefinitionFixtureLine("A second context line completes the introductory paragraph.", 72f, 84f, 360f),
            CreateDefinitionPairLine("API", "Application programming interface", 120f, columns),
            CreateDefinitionPairLine("CUI", "Controlled Unclassified Information", 140f, columns),
            CreateDefinitionPairLine("MFA", "Multi-factor authentication", 160f, columns),
            CreateDefinitionPairLine("SIEM", "Security information and event management", 180f, columns)
        ];
        return CreateDefinitionLayoutDocument([lines]);
    }

    private static PdfLayoutDocument CreateSemanticHtmlFixture(
        IReadOnlyList<PdfTextLine> lines,
        IReadOnlyList<PdfLayoutPath>? paths = null,
        IReadOnlyList<PdfLayoutVectorGroup>? vectorGroups = null,
        IReadOnlyList<PdfLayoutImage>? images = null,
        IReadOnlyList<PdfLayoutImageAsset>? imageAssets = null)
    {
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            [],
            images ?? [],
            paths ?? [],
            vectorGroups ?? [],
            [],
            []);
        return new PdfLayoutDocument([page], imageAssets ?? [], []);
    }

    private static PdfLayoutDocument CreateGraphicDensityLayoutFixture(PdfLayoutImageKind imageKind)
    {
        PdfTextLine[] lines = Enumerable.Range(0, 12)
            .Select(index => CreateScientificFixtureLine(
                $"Invoice item {index + 1:00}",
                72f,
                72f + index * 18f,
                120f))
            .ToArray();
        PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
        PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
        PdfLayoutColor gray = new(0.55f, 0.55f, 0.55f, 1f, "DeviceRGB");
        PdfLayoutPath[] paths = Enumerable.Range(0, 8)
            .Select(index => CreateSemanticRulePath(
                index,
                72f,
                300f + index * 12f,
                540f,
                300f + index * 12f,
                0.5f,
                gray))
            .ToArray();
        PdfLayoutImage[] images = Enumerable.Range(0, 2)
            .Select(index =>
            {
                PdfLayoutRectangle bounds = new(360f, 90f + index * 100f, 150f, 60f);
                return new PdfLayoutImage(
                    index,
                    $"graphic-density-{index}",
                    imageKind,
                    bounds,
                    new PdfLayoutTransform(bounds.Width, 0f, 0f, bounds.Height, bounds.X, bounds.Y),
                    150,
                    60,
                    8,
                    "DeviceRGB",
                    false,
                    imageKind is PdfLayoutImageKind.XObject ? $"Im{index}" : "complex-artwork");
            })
            .ToArray();
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            runs,
            lines,
            [],
            images,
            paths,
            [],
            [],
            []);
        PdfLayoutImageAsset[] assets = images
            .Select(image => new PdfLayoutImageAsset(
                image.AssetId,
                $"assets/images/{image.AssetId}.png",
                "image/png",
                [137, 80, 78, 71]))
            .ToArray();
        return new PdfLayoutDocument([page], assets, []);
    }

    private static PdfLayoutDocument CreateCompactHeaderGraphicLayoutFixture()
    {
        PdfTextLine[] lines =
        [
            CreateScientificFixtureLine("Raspberry Pi 4 Model B Datasheet", 340f, 48f, 200f),
            CreateScientificFixtureLine("Copyright Raspberry Pi (Trading) Ltd. 2024", 300f, 62f, 240f),
            CreateScientificFixtureLine("5 Electrical Specification", 72f, 122f, 190f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("Opening prose establishes ordinary body text.", 72f, 154f, 300f),
            CreateScientificFixtureLine("5.1 Timing", 72f, 196f, 90f, 12f, "Times-Bold"),
            CreateScientificFixtureLine("A second paragraph keeps this page in semantic flow.", 72f, 224f, 330f)
        ];
        PdfLayoutColor raspberry = new(0.75f, 0.02f, 0.20f, 1f, "DeviceRGB");
        PdfLayoutPath[] paths =
        [
            CreateFilledRectanglePath(0, new PdfLayoutRectangle(72f, 48f, 9f, 31f), raspberry),
            CreateFilledRectanglePath(1, new PdfLayoutRectangle(81f, 55f, 9f, 24f), raspberry),
            CreateFilledRectanglePath(2, new PdfLayoutRectangle(90f, 48f, 9f, 31f), raspberry),
            CreateSemanticRulePath(
                3,
                72f,
                84f,
                540f,
                84f,
                0.5f,
                new PdfLayoutColor(0f, 0f, 0f, 1f, "DeviceGray"))
        ];
        PdfLayoutVectorGroup group = new(
            0,
            null,
            0,
            2,
            new PdfLayoutRectangle(72f, 48f, 27f, 31f),
            null,
            1f,
            BlendMode.NORMAL,
            false,
            false);
        return CreateSemanticHtmlFixture(lines, paths, [group]);
    }

    private static PdfLayoutDocument CreateDenseTableWithMapLikePathDensityFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine("GPIO Alternate Functions", 72f, 42f, 180f, 14f, "Times-Bold"),
            CreateSemanticBoldTableRowLine(152f,
                ("GPIO", 72f, 30f),
                ("Pull", 130f, 30f),
                ("ALT0", 190f, 35f),
                ("ALT1", 250f, 35f),
                ("ALT2", 310f, 35f),
                ("ALT3", 370f, 35f),
                ("ALT4", 430f, 35f),
                ("ALT5", 500f, 35f))
        ];
        for (int index = 0; index < 18; index++)
        {
            lines.Add(CreateSemanticTableRowLine(
                180f + index * 28f,
                (index.ToString(CultureInfo.InvariantCulture), 72f, 30f),
                (index < 9 ? "High" : "Low", 130f, 30f),
                ($"SDA{index % 6}", 190f, 35f),
                ($"SA{index % 6}", 250f, 35f),
                ($"DPI{index}", 310f, 35f),
                ($"SPI{index % 6}", 370f, 35f),
                ($"TXD{index % 6}", 430f, 35f),
                ($"SCL{index % 6}", 500f, 35f)));
        }

        lines.Add(CreateScientificFixtureLine(
            "Table 5: GPIO Alternate Functions",
            218f,
            696f,
            176f));
        PdfLayoutColor black = new(0f, 0f, 0f, 1f, "DeviceGray");
        List<PdfLayoutPath> paths = [];
        for (int index = 0; index < 20; index++)
        {
            float y = 145f + index * 28f;
            paths.Add(CreateSemanticRulePath(index, 72f, y, 540f, y, 0.5f, black));
        }

        for (int index = 0; index < 21; index++)
        {
            paths.Add(CreateFilledRectanglePath(
                20 + index,
                new PdfLayoutRectangle(20f + index * 2f, 754f, 1f, 1f),
                black));
        }

        return CreateSemanticHtmlFixture(lines, paths);
    }

    private static PdfLayoutDocument CreateMapWithFalsePositiveTableFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateSemanticBoldTableRowLine(92f,
                ("North Gate", 36f, 82f),
                ("Cedar Trail", 190f, 82f),
                ("Lake Camp", 344f, 82f),
                ("East Ridge", 498f, 78f)),
            CreateSemanticTableRowLine(116f,
                ("West Beach", 36f, 82f),
                ("Creek Bend", 190f, 82f),
                ("Pine Hollow", 344f, 82f),
                ("Boat Launch", 498f, 78f)),
            CreateSemanticTableRowLine(140f,
                ("Old Quarry", 36f, 82f),
                ("River Ford", 190f, 82f),
                ("South Trail", 344f, 82f),
                ("Park Exit", 498f, 78f))
        ];
        string[] labels =
        [
            "Visitor center", "Scenic point", "Marsh loop", "Historic cabin",
            "Ranger station", "Picnic area", "Foot bridge", "Trail junction",
            "Camp one", "Camp two", "Lookout tower", "Meadow path",
            "Boundary marker", "Scale one km", "Creek crossing", "Hilltop",
            "Legend item", "Parking area"
        ];
        float[] xPositions = [42f, 206f, 370f, 518f];
        for (int index = 0; index < labels.Length; index++)
        {
            lines.Add(CreateScientificFixtureLine(
                labels[index],
                xPositions[index % xPositions.Length],
                226f + index / xPositions.Length * 108f,
                72f,
                9f));
        }

        return CreateSemanticHtmlFixture(
            lines,
            [CreateFilledRectanglePath(
                0,
                new PdfLayoutRectangle(0f, 0f, 612f, 792f),
                new PdfLayoutColor(0.84f, 0.93f, 0.82f, 1f, "DeviceRGB"))]);
    }

    private static PdfLayoutDocument CreateMixedDiagramAndTextLayoutFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine("Mixed Region Reference", 188f, 36f, 236f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("LOOP CORE", 82f, 112f, 92f, 10f, "Helvetica-Bold"),
            CreateScientificFixtureLine("DELTA RIDGE", 82f, 286f, 104f, 10f, "Helvetica-Bold"),
            CreateScientificFixtureLine("ARCH FLOW", 82f, 486f, 88f, 10f, "Helvetica-Bold")
        ];
        for (int index = 0; index < 18; index++)
        {
            lines.Add(CreateScientificFixtureLine(
                $"Instruction row {index + 1:00} remains in the dense prose region.",
                282f,
                100f + index * 22f,
                258f));
        }

        PdfLayoutColor diagramFill = new(0.88f, 0.92f, 0.97f, 1f, "DeviceRGB");
        PdfLayoutPath diagram = CreateFilledRectanglePath(
            43,
            new PdfLayoutRectangle(60f, 88f, 160f, 430f),
            diagramFill);
        return CreateSemanticHtmlFixture(lines, [diagram]);
    }

    private static PdfLayoutDocument CreateTaggedLabelledMapLayoutFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine(
                "Labelled trail map",
                36f,
                22f,
                190f,
                16f,
                "Helvetica-Bold")
        ];
        string[] labels =
        [
            "North trail",
            "River crossing",
            "Old quarry",
            "Lake overlook",
            "East gate",
            "Ranger station",
            "Cedar grove",
            "Foot bridge",
            "Picnic area",
            "South ridge",
            "Camp one",
            "Camp two",
            "Visitor center",
            "Marsh loop",
            "West beach",
            "Hilltop",
            "Creek bend",
            "Trail junction",
            "Scenic point",
            "Boat launch",
            "Pine hollow",
            "Lookout tower",
            "Meadow path",
            "Historic cabin",
            "South trail",
            "Park boundary",
            "Scale 1 km",
            "Legend item 04",
            "Legend item 05",
            "Legend item 06"
        ];
        float[] xPositions = [30f, 130f, 230f, 330f, 430f, 530f];
        float[] yPositions = [92f, 202f, 312f, 422f, 532f];
        for (int index = 0; index < labels.Length; index++)
        {
            lines.Add(CreateScientificFixtureLine(
                labels[index],
                xPositions[index % xPositions.Length],
                yPositions[index / xPositions.Length],
                64f,
                9f));
        }

        PdfLayoutColor mapFill = new(0.84f, 0.93f, 0.82f, 1f, "DeviceRGB");
        PdfLayoutDocument map = CreateSemanticHtmlFixture(
            lines,
            [CreateFilledRectanglePath(
                55,
                new PdfLayoutRectangle(0f, 0f, 612f, 792f),
                mapFill)]);
        return WithTaggedParagraphs(map, promoteFirstRunToHeading: true);
    }

    private static PdfLayoutDocument CreateTaggedTwoColumnInstructionLayoutFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine(
                "Tagged two-column guidance",
                54f,
                72f,
                210f,
                12f,
                "Helvetica-Bold")
        ];
        for (int index = 0; index < 14; index++)
        {
            lines.Add(CreateScientificFixtureLine(
                $"Left instruction {index + 1:00} remains in authored order.",
                54f,
                96f + index * 18f,
                210f));
        }

        for (int index = 0; index < 15; index++)
        {
            lines.Add(CreateScientificFixtureLine(
                $"Right instruction {index + 1:00} remains in authored order.",
                334f,
                72f + index * 18f,
                220f));
        }

        return WithTaggedParagraphs(
            CreateSemanticHtmlFixture(lines),
            promoteFirstRunToHeading: true);
    }

    private static PdfLayoutDocument WithTaggedParagraphs(
        PdfLayoutDocument layout,
        bool groupReceiptGuidance = false,
        bool groupRuledHeadings = false,
        bool promoteFirstRunToHeading = false)
    {
        PdfLayoutPage page = Assert.Single(layout.Pages);
        PdfTextRun[] pageRuns = page.Runs.ToArray();
        PdfTextRun[] receiptGuidanceRuns = groupReceiptGuidance
            ? pageRuns.Where(static run =>
                run.Text.StartsWith("Shared receipt guidance", StringComparison.Ordinal) ||
                run.Text.StartsWith("May be presented", StringComparison.Ordinal) ||
                run.Text.StartsWith("For receipt validity dates", StringComparison.Ordinal))
                .ToArray()
            : [];
        PdfTextRun[][] ruledHeadingRuns = groupRuledHeadings
            ? new[]
                {
                    new[] { "List A heading", "List A detail" },
                    new[] { "List B heading", "List B detail" },
                    new[] { "List C heading", "List C detail" },
                    new[] { "Centered lead-in first line", "Centered lead-in second line" }
                }
                .Select(texts => pageRuns
                    .Where(run => texts.Contains(run.Text, StringComparer.Ordinal))
                    .OrderBy(static run => run.Bounds.Y)
                    .ToArray())
                .ToArray()
            : [];
        List<PdfTaggedStructureKid> paragraphs = [];
        for (int index = 0; index < pageRuns.Length; index++)
        {
            PdfTextRun run = pageRuns[index];
            PdfTextRun[]? ruledHeadingGroup = ruledHeadingRuns.FirstOrDefault(group =>
                group.Contains(
                    run,
                    (IEqualityComparer<PdfTextRun>)ReferenceEqualityComparer.Instance));
            if (ruledHeadingGroup != null)
            {
                if (!ReferenceEquals(run, ruledHeadingGroup[0]))
                {
                    continue;
                }

                paragraphs.Add(new PdfTaggedElementKid(new PdfTaggedStructureElement(
                    "P",
                    "P",
                    PdfTaggedStructureKind.Paragraph,
                    actualText: null,
                    alternateDescription: null,
                    language: null,
                    title: null,
                    new PdfTaggedStructureAttributes(),
                    ruledHeadingGroup.Select(groupedRun =>
                        new PdfTaggedContentKid(new PdfTaggedContentReference(
                            page.PageNumber,
                            Array.IndexOf(pageRuns, groupedRun),
                            [groupedRun],
                            [])))
                        .Cast<PdfTaggedStructureKid>()
                        .ToArray())));
                continue;
            }

            if (receiptGuidanceRuns.Contains(
                run,
                (IEqualityComparer<PdfTextRun>)ReferenceEqualityComparer.Instance))
            {
                if (!ReferenceEquals(run, receiptGuidanceRuns[0]))
                {
                    continue;
                }

                paragraphs.Add(new PdfTaggedElementKid(new PdfTaggedStructureElement(
                    "P",
                    "P",
                    PdfTaggedStructureKind.Paragraph,
                    actualText: null,
                    alternateDescription: null,
                    language: null,
                    title: null,
                    new PdfTaggedStructureAttributes(),
                    receiptGuidanceRuns.Select(groupedRun =>
                        new PdfTaggedContentKid(new PdfTaggedContentReference(
                            page.PageNumber,
                            Array.IndexOf(pageRuns, groupedRun),
                            [groupedRun],
                            [])))
                        .Cast<PdfTaggedStructureKid>()
                        .ToArray())));
                continue;
            }

            bool isHeading = promoteFirstRunToHeading && index == 0;
            paragraphs.Add(new PdfTaggedElementKid(new PdfTaggedStructureElement(
                isHeading ? "H2" : "P",
                isHeading ? "H2" : "P",
                isHeading ? PdfTaggedStructureKind.Heading : PdfTaggedStructureKind.Paragraph,
                actualText: null,
                alternateDescription: null,
                language: null,
                title: null,
                new PdfTaggedStructureAttributes(),
                [new PdfTaggedContentKid(new PdfTaggedContentReference(
                    page.PageNumber,
                    index,
                    [run],
                    []))])));
        }

        PdfTaggedStructureElement document = new(
            "Document",
            "Document",
            PdfTaggedStructureKind.Document,
            actualText: null,
            alternateDescription: null,
            language: null,
            title: null,
            new PdfTaggedStructureAttributes(),
            paragraphs);
        return new PdfLayoutDocument(
            layout.Pages,
            layout.ImageAssets,
            layout.FontAssets,
            layout.Diagnostics,
            new PdfTaggedStructureDocument([document]));
    }

    private static PdfLayoutDocument CreateTaggedRuledThreeLaneLayoutFixture(
        bool includeMapLikePathDensity = false)
    {
        List<PdfTextLine> lines =
        [
            CreateScientificFixtureLine("Tagged ruled layout reference", 186f, 52f, 240f, 14f, "Times-Bold"),
            CreateScientificFixtureLine("Centered lead-in first line", 176f, 70f, 260f, 10f),
            CreateScientificFixtureLine("Centered lead-in second line", 196f, 82f, 220f, 10f),
            CreateScientificFixtureLine("List A heading", 82f, 112f, 70f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List A detail", 54f, 124f, 126f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List A primary content", 54f, 152f, 132f, 8f),
            CreateScientificFixtureLine("OR", 200f, 136f, 14f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List B heading", 268f, 112f, 72f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List B detail", 234f, 124f, 140f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List B primary content", 234f, 152f, 150f, 8f),
            CreateScientificFixtureLine("AND", 390f, 136f, 20f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List C heading", 452f, 112f, 72f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List C detail", 420f, 124f, 136f, 8f, "Helvetica-Bold"),
            CreateScientificFixtureLine("List C primary content", 420f, 152f, 144f, 8f),
            CreateScientificFixtureLine("Shared receipt guidance", 216f, 318f, 180f, 10f, "Helvetica-Bold"),
            CreateScientificFixtureLine("May be presented in place of a document listed above.", 126f, 330f, 360f, 10f),
            CreateScientificFixtureLine("For receipt validity dates, see the source guidance.", 156f, 342f, 300f, 10f),
            CreateScientificFixtureLine("List A receipt", 54f, 372f, 126f, 8f),
            CreateScientificFixtureLine("List B receipt", 234f, 372f, 140f, 8f),
            CreateScientificFixtureLine("List C receipt", 420f, 372f, 136f, 8f),
            CreateScientificFixtureLine("Closing prose remains outside the ruled region.", 72f, 548f, 360f)
        ];
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        PdfLayoutRectangle region = new(36f, 100f, 540f, 400f);
        List<PdfLayoutPath> paths =
        [
            CreateRuledGridOutlinePath(201, region, color),
            CreateSemanticRulePath(202, 198f, region.Y, 198f, region.Bottom, 0.5f, color),
            CreateSemanticRulePath(203, 216f, region.Y, 216f, region.Bottom, 0.5f, color),
            CreateSemanticRulePath(204, 402f, 142f, 402f, region.Bottom, 0.5f, color),
            CreateSemanticRulePath(205, region.X, 312f, region.Right, 312f, 0.5f, color),
            CreateSemanticRulePath(206, region.X, 350f, region.Right, 350f, 0.5f, color),
            CreateSemanticRulePath(207, 39f, 36f, 573f, 36f, 6f, color),
            CreateSemanticRulePath(208, region.X, 42f, region.Right, 42f, 0.72f, color),
            CreateSemanticRulePath(209, region.X, 142f, region.Right, 142f, 0.5f, color)
        ];
        if (includeMapLikePathDensity)
        {
            for (int index = 0; index < 31; index++)
            {
                float x = 12f + index * 18f;
                paths.Add(CreateSemanticRulePath(300 + index, x, 740f, x + 4f, 740f, 0.5f, color));
            }
        }

        return CreateSemanticHtmlFixture(lines, paths);
    }

    private static PdfLayoutPath CreateRuledGridOutlinePath(
        int index,
        PdfLayoutRectangle bounds,
        PdfLayoutColor color)
    {
        PdfLayoutStrokeStyle stroke = new(color, 0.5f, 0, 0, 10f, [], 0f);
        return new PdfLayoutPath(
            index,
            [
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, bounds.X, bounds.Y, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.Right, bounds.Y, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.Right, bounds.Bottom, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, bounds.X, bounds.Bottom, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.ClosePath, 0f, 0f, 0f, 0f, 0f, 0f)
            ],
            bounds,
            null,
            stroke,
            null);
    }

    private static PdfLayoutDocument CreateSideBySideSemanticRuleLayoutFixture()
    {
        List<PdfTextLine> lines = [];
        for (int index = 0; index < 12; index++)
        {
            float leftY = index < 6 ? 72f + index * 12f : 220f + (index - 6) * 12f;
            float rightY = 72f + index * 12f;
            lines.Add(CreateScientificFixtureLine($"Left column flow line {index + 1}", 72f, leftY, 210f));
            lines.Add(CreateScientificFixtureLine($"Right column flow line {index + 1}", 330f, rightY, 210f));
        }

        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        return CreateSemanticHtmlFixture(
            lines,
            [CreateSemanticRulePath(11, 72f, 176f, 290f, 176f, 0.5f, color)]);
    }

    private static PdfLayoutPath CreateSemanticCalloutPath(PdfLayoutRectangle bounds)
    {
        PdfLayoutColor fill = new(0.92f, 0.94f, 0.96f, 1f, "DeviceRGB");
        PdfLayoutStrokeStyle stroke = new(
            new PdfLayoutColor(0.2f, 0.4f, 0.6f, 1f, "DeviceRGB"),
            1.5f,
            0,
            0,
            10f,
            [],
            0f);
        return new PdfLayoutPath(0, [], bounds, fill, stroke, fillRule: 1);
    }

    private static PdfLayoutPath CreateSemanticRulePath(
        int index,
        float startX,
        float startY,
        float endX,
        float endY,
        float strokeWidth,
        PdfLayoutColor color)
    {
        PdfLayoutStrokeStyle stroke = new(color, strokeWidth, 0, 0, 10f, [], 0f);
        return new PdfLayoutPath(
            index,
            [
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.MoveTo, startX, startY, 0f, 0f, 0f, 0f),
                new PdfLayoutPathCommand(PdfLayoutPathCommandKind.LineTo, endX, endY, 0f, 0f, 0f, 0f)
            ],
            new PdfLayoutRectangle(
                MathF.Min(startX, endX),
                MathF.Min(startY, endY),
                MathF.Abs(endX - startX),
                MathF.Abs(endY - startY)),
            null,
            stroke,
            null);
    }

    private static PdfLayoutDocument CreateDefinitionListAliasLayoutFixture()
    {
        List<PdfTextLine> lines =
        [
            CreateDefinitionFixtureLine("Opening context establishes ordinary body text for semantic inference.", 72f, 72f, 410f),
            CreateDefinitionFixtureLine("A second context line completes the introductory paragraph.", 72f, 84f, 360f),
            CreateDefinitionPairLine("API", "Application programming interfaces provide", 120f, columns: true),
            CreateDefinitionPairLine("application interface", "access to reusable software operations.", 140f, columns: true),
            CreateDefinitionPairLine("CUI", "Controlled Unclassified Information", 164f, columns: true),
            CreateDefinitionPairLine("MFA", "Multi-factor authentication", 184f, columns: true),
            CreateDefinitionPairLine("SIEM", "Security information and event management", 204f, columns: true)
        ];
        return CreateDefinitionLayoutDocument([lines]);
    }

    private static PdfLayoutDocument CreateCrossPageDefinitionListLayoutFixture(bool definitionContinues = true)
    {
        List<PdfTextLine> firstPage =
        [
            CreateDefinitionFixtureLine("agency", 72f, 520f, 48f, "Times-Bold"),
            CreateDefinitionFixtureLine("An executive department or government organization.", 72f, 532f, 330f),
            CreateDefinitionFixtureLine("assessment", 72f, 556f, 70f, "Times-Bold"),
            CreateDefinitionFixtureLine("See security control assessment.", 72f, 568f, 220f),
            CreateDefinitionFixtureLine("audit log", 72f, 592f, 60f, "Times-Bold"),
            CreateDefinitionFixtureLine("A chronological record of system activity.", 72f, 604f, 280f),
            CreateDefinitionFixtureLine("common secure configuration", 72f, 628f, 180f, "Times-Bold"),
            CreateDefinitionFixtureLine(
                definitionContinues ? "Recognized benchmarks for systems that meet" : "Recognized benchmarks for systems. [79]",
                72f,
                640f,
                300f)
        ];
        List<PdfTextLine> secondPage =
        [
            CreateDefinitionFixtureLine("May 2024", 72f, 51f, 70f),
            .. (definitionContinues
                ? new[] { CreateDefinitionFixtureLine("operational requirements and implementation guidance.", 72f, 75f, 340f) }
                : Array.Empty<PdfTextLine>()),
            CreateDefinitionFixtureLine("confidentiality", 72f, 110f, 90f, "Times-Bold"),
            CreateDefinitionFixtureLine("Preserving authorized restrictions on information access.", 72f, 122f, 360f),
            CreateDefinitionFixtureLine("configuration management", 72f, 146f, 160f, "Times-Bold"),
            CreateDefinitionFixtureLine("Activities that maintain the integrity of system configurations.", 72f, 158f, 390f),
            CreateDefinitionFixtureLine("controlled area", 72f, 182f, 100f, "Times-Bold"),
            CreateDefinitionFixtureLine("An area with sufficient physical and procedural protections.", 72f, 194f, 380f),
            CreateDefinitionFixtureLine("external network", 72f, 218f, 100f, "Times-Bold"),
            CreateDefinitionFixtureLine("A network not controlled by the organization.", 72f, 230f, 300f)
        ];
        return CreateDefinitionLayoutDocument([firstPage, secondPage]);
    }

    private static PdfTextLine CreateDefinitionPairLine(
        string term,
        string definition,
        float y,
        bool columns)
    {
        const float fontSize = 10f;
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        float termWidth = columns ? 60f : MathF.Max(12f, term.Length * 6f);
        float definitionX = columns ? 210f : 72f + termWidth;
        PdfTextRun termRun = CreateRun(
            term,
            "Times-Bold",
            fontSize,
            new PdfLayoutRectangle(72f, y, termWidth, 7.5f),
            color);
        PdfTextRun definitionRun = CreateRun(
            (columns ? "" : " ") + definition,
            "Times-Roman",
            fontSize,
            new PdfLayoutRectangle(definitionX, y, 300f, 7.5f),
            color);
        PdfTextRun[] runs = [termRun, definitionRun];
        return new PdfTextLine(
            term + " " + definition,
            new PdfLayoutRectangle(72f, y, definitionX + 300f - 72f, 7.5f),
            runs);
    }

    private static PdfTextLine CreateDefinitionFixtureLine(
        string text,
        float x,
        float y,
        float width,
        string fontName = "Times-Roman")
    {
        const float fontSize = 10f;
        PdfLayoutColor color = new(0f, 0f, 0f, 1f, "DeviceGray");
        PdfLayoutRectangle bounds = new(x, y, width, 7.5f);
        PdfTextRun run = CreateRun(text, fontName, fontSize, bounds, color);
        return new PdfTextLine(text, bounds, [run]);
    }

    private static PdfLayoutDocument CreateDefinitionLayoutDocument(
        IReadOnlyList<IReadOnlyList<PdfTextLine>> pageLines)
    {
        PdfLayoutRectangle pageBounds = new(0f, 0f, 612f, 792f);
        PdfLayoutPage[] pages = pageLines
            .Select((lines, index) =>
            {
                PdfTextRun[] runs = lines.SelectMany(static line => line.Runs).ToArray();
                PdfTextGlyph[] glyphs = runs.SelectMany(static run => run.Glyphs).ToArray();
                return new PdfLayoutPage(
                    index + 1,
                    pageBounds,
                    pageBounds,
                    pageBounds.Width,
                    pageBounds.Height,
                    0,
                    glyphs,
                    runs,
                    lines,
                    [],
                    [],
                    [],
                    [],
                    [],
                    [],
                    []);
            })
            .ToArray();
        return new PdfLayoutDocument(pages, []);
    }

    private static PDDocument CreateTextDocument(string contentStream)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        COSDictionary pageDictionary = (COSDictionary)page.GetCOSObject();
        pageDictionary.SetItem(COSName.RESOURCES, CreateDefaultResourcesDictionary());
        pageDictionary.SetItem(COSName.CONTENTS, CreateContentStream(contentStream));
        return document;
    }

    private static PDDocument CreateOverlappingFormControlDocument()
    {
        PDDocument document = CreateTextDocument("""
            BT /F1 11 Tf 40 638 Td
            (3a. PLACE OF BIRTH \(Include city and state or country\)) Tj
            ET
            1 w
            40 612 m
            560 612 l
            S
            BT /F1 11 Tf 68 574 Td
            (Confirmed) Tj
            ET
            """);
        PDPage page = document.GetPage(0);
        PDAcroForm acroForm = new(document);
        document.GetDocumentCatalog().SetAcroForm(acroForm);

        PDTextField placeOfBirth = new(acroForm);
        placeOfBirth.SetPartialName("placeOfBirth");
        ((COSDictionary)placeOfBirth.GetCOSObject()).SetString(
            COSName.GetPDFName("TU"),
            "Place of birth, including city and country");
        PDCheckBox confirmed = new(acroForm);
        confirmed.SetPartialName("confirmed");

        List<PDAnnotationWidget> annotations = [];
        SetFormWidgets(
            placeOfBirth,
            [CreateFormControlWidget(page, new PDRectangle(40, 610, 520, 32))],
            annotations);
        SetFormWidgets(
            confirmed,
            [CreateFormControlWidget(page, new PDRectangle(40, 570, 18, 18))],
            annotations);
        acroForm.SetFields([placeOfBirth, confirmed]);
        page.SetAnnotations(annotations.Cast<PDAnnotation>().ToList());
        return document;
    }

    private static void SetFormWidgets(
        PDField field,
        IList<PDAnnotationWidget> widgets,
        List<PDAnnotationWidget> annotations)
    {
        field.SetWidgets(widgets);
        annotations.AddRange(widgets);
    }

    private static PDAnnotationWidget CreateFormControlWidget(PDPage page, PDRectangle rectangle)
    {
        PDAnnotationWidget widget = new();
        widget.SetRectangle(rectangle);
        widget.SetPage(page);
        return widget;
    }

    private static void AssertControlGeometry(
        LocatorBoundingBoxResult pageBox,
        LocatorBoundingBoxResult controlBox,
        PdfLayoutRectangle expected,
        float cssPixelsPerPoint,
        float tolerancePx)
    {
        AssertWithin(tolerancePx, expected.X * cssPixelsPerPoint, (float)(controlBox.X - pageBox.X));
        AssertWithin(tolerancePx, expected.Y * cssPixelsPerPoint, (float)(controlBox.Y - pageBox.Y));
        AssertWithin(tolerancePx, expected.Width * cssPixelsPerPoint, (float)controlBox.Width);
        AssertWithin(tolerancePx, expected.Height * cssPixelsPerPoint, (float)controlBox.Height);
    }

    private static bool RectanglesOverlap(LocatorBoundingBoxResult first, LocatorBoundingBoxResult second)
    {
        return first.X < second.X + second.Width &&
            first.X + first.Width > second.X &&
            first.Y < second.Y + second.Height &&
            first.Y + first.Height > second.Y;
    }

    private static PDDocument CreateContinuingSectionDocument()
    {
        PDDocument document = new();
        string[] pageContent =
        [
            """
            BT /F1 14 Tf 72 735 Td (1 Continuing Section) Tj ET
            BT /F1 10 Tf 72 700 Td (First-page content ends here.) Tj ET
            BT /F1 10 Tf 72 684 Td (The section has enough body text for inference.) Tj ET
            BT /F1 10 Tf 72 668 Td (This final sentence also ends on page one.) Tj ET
            """,
            """
            BT /F1 10 Tf 72 735 Td (Second-page content remains in the section.) Tj ET
            BT /F1 10 Tf 72 719 Td (Another complete line prevents sparse fallback.) Tj ET
            """
        ];
        foreach (string content in pageContent)
        {
            PDPage page = new();
            document.AddPage(page);
            COSDictionary pageDictionary = (COSDictionary)page.GetCOSObject();
            pageDictionary.SetItem(COSName.RESOURCES, CreateDefaultResourcesDictionary());
            pageDictionary.SetItem(COSName.CONTENTS, CreateContentStream(content));
        }

        return document;
    }

    private static PDDocument CreateThreeColumnDocument(bool includeRuledTable)
    {
        StringBuilder content = new();
        content.AppendLine("BT /F1 16 Tf 150 750 Td (Three-Column Field Notes) Tj ET");
        content.AppendLine("BT /F1 10 Tf 195 730 Td (Measured source header) Tj ET");
        for (int index = 1; index <= 14; index++)
        {
            int y = 680 - (index - 1) * 14;
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 8 Tf 42 {0} Td (Alpha column {1:00} compact note) Tj ET\n",
                y,
                index);
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 8 Tf 194 {0} Td (Middle column {1:00} carries wider field notes) Tj ET\n",
                y - 4,
                index);
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 8 Tf 390 {0} Td (Right column {1:00} moderate copy) Tj ET\n",
                y - 8,
                index);
        }

        if (includeRuledTable)
        {
            content.AppendLine("0.5 w");
            for (int y = 692; y >= 482; y -= 14)
            {
                content.AppendFormat(CultureInfo.InvariantCulture, "36 {0} m 552 {0} l S\n", y);
            }

            foreach (int x in new[] { 36, 184, 380, 552 })
            {
                content.AppendFormat(CultureInfo.InvariantCulture, "{0} 482 m {0} 692 l S\n", x);
            }
        }

        return CreateTextDocument(content.ToString());
    }

    private static PDDocument CreateTwoColumnDocument(bool includeRuledTable)
    {
        return CreateTwoColumnDocument(includeRuledTable ? RuledTableLayout.Left : RuledTableLayout.None);
    }

    private static PDDocument CreateTwoColumnDocumentWithOrderedList(bool includeCrossColumnText = false)
    {
        StringBuilder content = new();
        content.AppendLine("BT /F1 16 Tf 190 760 Td (Two-Column Guidance) Tj ET");
        content.AppendLine("BT /F1 11 Tf 220 740 Td (Spanning source header) Tj ET");
        for (int index = 1; index <= 12; index++)
        {
            int y = 700 - (index - 1) * 16;
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 10 Tf 72 {0} Td (Left body {1:00} source line reaches near gutter) Tj ET\n",
                y,
                index);
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 10 Tf 330 {0} Td (Right body {1:00} source line reaches page edge) Tj ET\n",
                y,
                index);
        }

        if (includeCrossColumnText)
        {
            content.AppendLine("BT /F1 10 Tf 72 500 Td (1. First certification instruction reaches near gutter) Tj ET");
            content.AppendLine("BT /F1 10 Tf 330 500 Td (Right list note 1) Tj ET");
            content.AppendLine("BT /F1 10 Tf 72 484 Td (2. Second certification instruction reaches near gutter) Tj ET");
            content.AppendLine("BT /F1 10 Tf 330 484 Td (Right list note 2) Tj ET");
            content.AppendLine("BT /F1 10 Tf 72 468 Td (3. Third certification instruction reaches near gutter) Tj ET");
            content.AppendLine("BT /F1 10 Tf 330 468 Td (Right list note 3) Tj ET");
        }
        else
        {
            content.AppendLine("BT /F1 10 Tf 72 500 Td (1. First certification step) Tj ET");
            content.AppendLine("BT /F1 10 Tf 72 484 Td (2. Second certification step) Tj ET");
            content.AppendLine("BT /F1 10 Tf 72 468 Td (3. Third certification step) Tj ET");
        }

        return CreateTextDocument(content.ToString());
    }

    private static PDDocument CreateTwoColumnDocument(RuledTableLayout ruledTableLayout)
    {
        StringBuilder content = new();
        content.AppendLine("BT /F1 16 Tf 190 760 Td (Two-Column Guidance) Tj ET");
        content.AppendLine("BT /F1 11 Tf 220 740 Td (Spanning source header) Tj ET");
        for (int index = 1; index <= 12; index++)
        {
            int y = 700 - (index - 1) * 16;
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 10 Tf 72 {0} Td (Left body {1:00} source line reaches near gutter) Tj ET\n",
                y,
                index);
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 10 Tf 330 {0} Td (Right body {1:00} source line reaches page edge) Tj ET\n",
                y,
                index);
        }

        if (ruledTableLayout is RuledTableLayout.Left or RuledTableLayout.SideBySide)
        {
            AppendRuledTable(content, 72, 160, 248, 290, ruledTableLayout == RuledTableLayout.Left ? "Table" : "Left");
        }

        if (ruledTableLayout == RuledTableLayout.SideBySide)
        {
            content.AppendLine("72 720 m 548 720 l S");
            AppendRuledTable(content, 330, 418, 506, 548, "Right");
        }

        if (ruledTableLayout == RuledTableLayout.FullWidth)
        {
            AppendRuledTable(content, 72, 230, 390, 548, "Full");
        }

        return CreateTextDocument(content.ToString());
    }

    private static void AppendRuledTable(
        StringBuilder content,
        int left,
        int firstDivider,
        int secondDivider,
        int right,
        string label)
    {
        content.AppendLine("0.5 w");
        foreach (int y in new[] { 490, 472, 454, 436 })
        {
            content.AppendFormat(CultureInfo.InvariantCulture, "{0} {1} m {2} {1} l S\n", left, y, right);
        }

        foreach (int x in new[] { left, firstDivider, secondDivider, right })
        {
            content.AppendFormat(CultureInfo.InvariantCulture, "{0} 436 m {0} 490 l S\n", x);
        }

        int[] textLefts = [left + 6, firstDivider + 10, secondDivider + 10];
        for (int row = 1; row <= 3; row++)
        {
            int y = 476 - (row - 1) * 18;
            for (int column = 0; column < textLefts.Length; column++)
            {
                content.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "BT /F1 8 Tf {0} {1} Td ({2} {3}{4}) Tj ET\n",
                    textLefts[column],
                    y,
                    label,
                    (char)('A' + column),
                    row);
            }
        }
    }

    private static PDDocument CreateFilledTableDocument()
    {
        StringBuilder content = new();
        content.AppendLine("BT /F1 16 Tf 190 760 Td (Filled Table Guidance) Tj ET");
        content.AppendLine("BT /F1 11 Tf 220 740 Td (Spanning source header) Tj ET");
        for (int index = 1; index <= 12; index++)
        {
            int y = 700 - (index - 1) * 16;
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 10 Tf 72 {0} Td (Left body {1:00} source line reaches near gutter) Tj ET\n",
                y,
                index);
            content.AppendFormat(
                CultureInfo.InvariantCulture,
                "BT /F1 10 Tf 330 {0} Td (Right body {1:00} source line reaches page edge) Tj ET\n",
                y,
                index);
        }

        content.AppendLine("1 1 0 rg 78 474.8 32 6.4 re f");
        content.AppendLine("0 g 0 G");
        AppendRuledTable(content, 72, 160, 248, 290, "Table");
        return CreateTextDocument(content.ToString());
    }

    private enum RuledTableLayout
    {
        None,
        Left,
        SideBySide,
        FullWidth
    }

    private static PDDocument CreateEmbeddedTrueTypeDocument(byte[] fontBytes)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        TrueTypeFont trueTypeFont = new TTFParser().Parse(fontBytes);
        COSDictionary descriptor = new();
        descriptor.SetItem(COSName.GetPDFName("FontFile2"), CreateBinaryStream(document, fontBytes));

        COSDictionary fontDictionary = new();
        fontDictionary.SetName(COSName.GetPDFName("Subtype"), "TrueType");
        fontDictionary.SetName(COSName.GetPDFName("BaseFont"), "EmbeddedLiberation");
        fontDictionary.SetItem(COSName.GetPDFName("FontDescriptor"), descriptor);

        PDResources resources = new();
        resources.Put(COSName.GetPDFName("F1"), new PDTrueTypeFont(fontDictionary, trueTypeFont));
        page.SetResources(resources);

        COSDictionary pageDictionary = (COSDictionary)page.GetCOSObject();
        pageDictionary.SetItem(COSName.CONTENTS, CreateContentStream("""
            BT
            /F1 12 Tf
            72 700 Td
            (Embedded font) Tj
            ET
            """));
        return document;
    }

    private static byte[] CreateMinimalRawType1Cff()
    {
        byte[] nameIndex = BuildCffIndex([Encoding.ASCII.GetBytes("RawCff")]);
        byte[] stringIndex = BuildCffIndex([]);
        byte[] globalSubrIndex = BuildCffIndex([]);
        byte[] privateDictionary = BuildCffDictionary(
            EncodeCffInteger(0),
            EncodeCffInteger(10),
            [6]);
        byte[] charStringsIndex = BuildCffIndex([[14], [14]]);
        byte[] charset = [0, 0, 34]; // format 0; glyph 1 is the standard CFF "A" SID.
        byte[] topDictionary = [];
        while (true)
        {
            byte[] topDictionaryIndex = BuildCffIndex([topDictionary]);
            int prefixLength = 4 + nameIndex.Length + topDictionaryIndex.Length + stringIndex.Length + globalSubrIndex.Length;
            int charStringsOffset = prefixLength;
            int charsetOffset = charStringsOffset + charStringsIndex.Length;
            int privateOffset = charsetOffset + charset.Length;
            byte[] nextTopDictionary = BuildCffDictionary(
                EncodeCffInteger(0), EncodeCffInteger(0), EncodeCffInteger(500), EncodeCffInteger(700), [5],
                EncodeCffInteger(charStringsOffset), [17],
                EncodeCffInteger(charsetOffset), [15],
                EncodeCffInteger(privateDictionary.Length), EncodeCffInteger(privateOffset), [18]);
            if (nextTopDictionary.SequenceEqual(topDictionary))
            {
                topDictionary = nextTopDictionary;
                break;
            }

            topDictionary = nextTopDictionary;
        }

        using MemoryStream output = new();
        output.Write([1, 0, 4, 1]);
        output.Write(nameIndex);
        output.Write(BuildCffIndex([topDictionary]));
        output.Write(stringIndex);
        output.Write(globalSubrIndex);
        output.Write(charStringsIndex);
        output.Write(charset);
        output.Write(privateDictionary);
        return output.ToArray();
    }

    private static byte[] BuildCffDictionary(params byte[][] parts)
    {
        using MemoryStream output = new();
        foreach (byte[] part in parts)
        {
            output.Write(part);
        }

        return output.ToArray();
    }

    private static byte[] BuildCffIndex(byte[][] objects)
    {
        using MemoryStream output = new();
        output.WriteByte((byte)(objects.Length >> 8));
        output.WriteByte((byte)objects.Length);
        if (objects.Length == 0)
        {
            return output.ToArray();
        }

        output.WriteByte(1);
        int offset = 1;
        output.WriteByte(1);
        foreach (byte[] item in objects)
        {
            offset += item.Length;
            output.WriteByte((byte)offset);
        }

        foreach (byte[] item in objects)
        {
            output.Write(item);
        }

        return output.ToArray();
    }

    private static byte[] EncodeCffInteger(int value)
    {
        if (value is >= -107 and <= 107)
        {
            return [(byte)(value + 139)];
        }

        if (value is >= 108 and <= 1131)
        {
            int adjusted = value - 108;
            return [(byte)(247 + adjusted / 256), (byte)(adjusted % 256)];
        }

        if (value is >= -1131 and <= -108)
        {
            int adjusted = -value - 108;
            return [(byte)(251 + adjusted / 256), (byte)(adjusted % 256)];
        }

        return [28, (byte)(value >> 8), (byte)value];
    }

    private static PDDocument CreateLinkedTextDocument(float textY = 700)
    {
        PDDocument document = CreateTextDocument($"""
            BT
            /F1 12 Tf
            72 {textY.ToString(CultureInfo.InvariantCulture)} Td
            (Linked text) Tj
            ET
            """);
        PDAnnotationLink link = new();
        link.SetRectangle(new PDRectangle(72, textY - 20, 120, 24));
        PDActionURI action = new();
        action.SetURI("https://example.com/pdfbox");
        link.SetAction(action);
        document.GetPage(0).SetAnnotations([link]);
        return document;
    }

    private static PDDocument CreateImageDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        byte[] rgb =
        [
            255, 0, 0,
            0, 255, 0,
            0, 0, 255,
            255, 255, 255
        ];
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, rgb, 2, 2, 8, 3);
        using (PDPageContentStream content = new(document, page))
        {
            content.DrawImage(image, 72, 600, 120, 60);
        }

        return document;
    }

    private static PDDocument CreateScanImageWithTextDocument(bool paintText, float imageWidth, float imageHeight)
    {
        string renderingMode = paintText ? "0" : "3";
        PDDocument document = CreateTextDocument($"""
            BT
            /F1 12 Tf
            {renderingMode} Tr
            72 700 Td
            (Searchable OCR text remains available without painting over the scanned page.) Tj
            ET
            """);
        PDPage page = document.GetPage(0);
        const int pixelWidth = 306;
        const int pixelHeight = 396;
        byte[] rgb = new byte[pixelWidth * pixelHeight * 3];
        Array.Fill(rgb, (byte)232);
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, rgb, pixelWidth, pixelHeight, 8, 3);
        using (PDPageContentStream content = new(document, page, PDPageContentStream.AppendMode.PREPEND, true))
        {
            content.DrawImage(image, 0, 0, imageWidth, imageHeight);
        }

        return document;
    }

    private static PDDocument CreateCoverTitleCompositionDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDType1Font titleFont = new(PDType1Font.FontName.HELVETICA_BOLD);
        PDType1Font bodyFont = new(PDType1Font.FontName.HELVETICA);
        PDImageXObject updateMark = LosslessFactory.CreateFromRawData(document, [96, 96, 96], 1, 1, 8, 3);
        PDImageXObject logo = LosslessFactory.CreateFromRawData(document, [36, 112, 168], 1, 1, 8, 3);
        using (PDPageContentStream content = new(document, page))
        {
            content.DrawImage(updateMark, 24, 714, 48, 48);
            WriteCompositeFixtureLine(content, titleFont, "Technical Publication 42", 334, 690, 18);
            WriteRightAlignedFixtureLine(content, titleFont, "Designing Secure Systems", 540, 650, 26);
            WriteRightAlignedFixtureLine(content, titleFont, "Across Public Networks", 540, 616, 26);
            WriteRightAlignedFixtureLine(content, titleFont, "For Modern Operations", 540, 582, 26);

            content.SetStrokingColor(0.25f);
            content.MoveTo(72, 562);
            content.LineTo(220, 562);
            content.Stroke();

            WriteRightAlignedFixtureLine(content, bodyFont, "Morgan Lee", 540, 520, 13);
            WriteRightAlignedFixtureLine(content, bodyFont, "Avery Chen", 540, 502, 13);
            WriteRightAlignedFixtureLine(content, bodyFont, "Prepared for public release and broad technical review", 540, 460, 11);
            WriteRightAlignedFixtureLine(content, bodyFont, "Reference edition for infrastructure planning teams", 540, 444, 11);
            WriteRightAlignedFixtureLine(content, bodyFont, "Supporting notes describe the intended operating context", 540, 428, 11);
            WriteRightAlignedFixtureLine(content, bodyFont, "Distribution remains available without access restrictions", 540, 412, 11);
            content.DrawImage(logo, 360, 30, 180, 36);
        }

        return document;
    }

    private static PDDocument CreateMixedSizeSameBaselineTitleDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDType1Font font = new(PDType1Font.FontName.HELVETICA);
        using (PDPageContentStream content = new(document, page))
        {
            float titleX = 70f;
            const float titleBaseline = 690f;
            titleX = WriteMixedSizeTitleWord(content, font, "ADAM:", titleX, titleBaseline);
            titleX += 7f;
            titleX = WriteMixedSizeTitleWord(content, font, "A", titleX, titleBaseline);
            titleX += 7f;
            titleX = WriteMixedSizeTitleWord(content, font, "METHOD", titleX, titleBaseline);
            titleX += 7f;
            titleX = WriteMixedSizeTitleWord(content, font, "FOR", titleX, titleBaseline);
            titleX += 7f;
            titleX = WriteMixedSizeTitleWord(content, font, "STOCHASTIC", titleX, titleBaseline);
            titleX += 7f;
            WriteMixedSizeTitleWord(content, font, "OPTIMIZATION", titleX, titleBaseline);

            WriteCompositeFixtureLine(content, font, "STACKED HEADING ONE", 190, 620, 16);
            WriteCompositeFixtureLine(content, font, "STACKED HEADING TWO", 190, 585, 16);
            for (int index = 0; index < 8; index++)
            {
                WriteCompositeFixtureLine(
                    content,
                    font,
                    $"Body line {index + 1} provides enough ordinary prose to establish the document body size.",
                    72,
                    520 - index * 14,
                    10);
            }
        }

        return document;
    }

    private static float WriteMixedSizeTitleWord(
        PDPageContentStream content,
        PDFont font,
        string word,
        float x,
        float y)
    {
        const float initialSize = 22f;
        const float smallCapsSize = 16f;
        WriteCompositeFixtureLine(content, font, word[..1], x, y, initialSize);
        x += font.GetStringWidth(word[..1]) / 1000f * initialSize;
        if (word.Length > 1)
        {
            WriteCompositeFixtureLine(content, font, word[1..], x, y, smallCapsSize);
            x += font.GetStringWidth(word[1..]) / 1000f * smallCapsSize;
        }

        return x;
    }

    private static void WriteRightAlignedFixtureLine(
        PDPageContentStream content,
        PDFont font,
        string text,
        float right,
        float y,
        float fontSize)
    {
        float width = font.GetStringWidth(text) / 1000f * fontSize;
        WriteCompositeFixtureLine(content, font, text, right - width, y, fontSize);
    }

    private static PDDocument CreateSideBySideImageDocument(bool includeCaption, bool clipSecondImage)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDImageXObject firstImage = LosslessFactory.CreateFromRawData(document, [192, 48, 48], 1, 1, 8, 3);
        PDImageXObject secondImage = LosslessFactory.CreateFromRawData(document, [48, 96, 192], 1, 1, 8, 3);
        PDType1Font font = new(PDType1Font.FontName.HELVETICA);
        using (PDPageContentStream content = new(document, page))
        {
            WriteCompositeFixtureBody(content, font);
            content.DrawImage(firstImage, 72, 420, 120, 90);
            if (clipSecondImage)
            {
                content.SaveGraphicsState();
                content.AddRect(204, 420, 90, 90);
                content.Clip();
                content.DrawImage(secondImage, 204, 390, 180, 120);
                content.RestoreGraphicsState();
            }
            else
            {
                content.DrawImage(secondImage, 204, 420, 120, 90);
            }

            if (includeCaption)
            {
                WriteCompositeFixtureLine(content, font, "Figure 1: Side-by-side composite.", 72, 398, 9);
            }
            else
            {
                WriteCompositeFixtureLine(content, font, "These nearby images belong to separate body examples.", 72, 398, 9);
            }
        }

        return document;
    }

    private static PDDocument CreateGridImageDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, [64, 160, 96], 1, 1, 8, 3);
        PDType1Font font = new(PDType1Font.FontName.HELVETICA);
        using (PDPageContentStream content = new(document, page))
        {
            WriteCompositeFixtureBody(content, font);
            content.DrawImage(image, 150, 480, 80, 60);
            content.DrawImage(image, 238, 480, 80, 60);
            content.DrawImage(image, 150, 412, 80, 60);
            content.DrawImage(image, 238, 412, 80, 60);
            WriteCompositeFixtureLine(content, font, "Figure 1: Four-panel grid.", 150, 390, 9);
        }

        return document;
    }

    private static void WriteCompositeFixtureBody(PDPageContentStream content, PDFont font)
    {
        for (int index = 0; index < 10; index++)
        {
            WriteCompositeFixtureLine(
                content,
                font,
                $"Body line {index + 1} keeps semantic flow active for this focused fixture.",
                72,
                750 - index * 14,
                10);
        }
    }

    private static void WriteCompositeFixtureLine(
        PDPageContentStream content,
        PDFont font,
        string text,
        float x,
        float y,
        float fontSize)
    {
        content.BeginText();
        content.SetFont(font, fontSize);
        content.NewLineAtOffset(x, y);
        content.ShowText(text);
        content.EndText();
    }

    private static PDDocument CreateRotatedCroppedImageDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        page.SetCropBox(new PDRectangle(10, 20, 200, 300));
        page.SetRotation(90);
        document.AddPage(page);
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, [255, 255, 255], 1, 1, 8, 3);
        using (PDPageContentStream content = new(document, page))
        {
            content.DrawImage(image, 40, 70, 50, 30);
        }

        return document;
    }

    private static PDDocument CreateRepeatedImageDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        byte[] rgb =
        [
            255, 0, 0,
            0, 255, 0,
            0, 0, 255,
            255, 255, 255
        ];
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, rgb, 2, 2, 8, 3);
        using (PDPageContentStream content = new(document, page))
        {
            content.DrawImage(image, 72, 600, 120, 60);
            content.DrawImage(image, 240, 600, 120, 60);
        }

        return document;
    }

    private static PDDocument CreateImageWithVectorBackdropDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        byte[] rgb =
        [
            255, 0, 0,
            0, 255, 0,
            0, 0, 255,
            255, 255, 255
        ];
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, rgb, 2, 2, 8, 3);
        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(1f, 1f, 1f);
            content.AddRect(60, 590, 144, 80);
            content.Fill();
            content.DrawImage(image, 72, 600, 120, 60);
            content.SetNonStrokingColor(1f, 0f, 0f);
            content.AddRect(210, 600, 12, 12);
            content.Fill();
        }

        return document;
    }

    private static PDDocument CreateImageAndVectorDocument(bool imageFirst)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDImageXObject image = LosslessFactory.CreateFromRawData(document, [255, 255, 255], 1, 1, 8, 3);
        using PDPageContentStream content = new(document, page);
        if (imageFirst)
        {
            content.DrawImage(image, 72, 600, 120, 60);
        }

        content.AddRect(72, 600, 120, 60);
        content.Fill();
        if (!imageFirst)
        {
            content.DrawImage(image, 72, 600, 120, 60);
        }

        return document;
    }

    private static PDDocument CreateLayeredArtworkDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDImageXObject image = LosslessFactory.CreateFromRawData(
            document,
            [255, 255, 255],
            1,
            1,
            8,
            3);
        COSDictionary functionDictionary = new();
        functionDictionary.SetInt(COSName.FUNCTION_TYPE, 2);
        functionDictionary.SetItem(COSName.DOMAIN, COSArray.Of(0f, 1f));
        functionDictionary.SetItem(COSName.C0, COSArray.Of(0.15f, 0.55f, 0.9f));
        functionDictionary.SetItem(COSName.C1, COSArray.Of(0.3f, 0.8f, 0.35f));
        functionDictionary.SetFloat(COSName.N, 1f);
        PDShadingType2 shading = new(new COSDictionary());
        shading.SetShadingType(PDShading.SHADING_TYPE2);
        shading.SetColorSpace(PDDeviceRGB.Instance);
        shading.SetCoords(COSArray.Of(72f, 630f, 192f, 630f));
        shading.SetFunction(new PDFunctionType2(functionDictionary));

        using PDPageContentStream content = new(document, page);
        content.DrawImage(image, 72, 600, 120, 60);
        content.SaveGraphicsState();
        content.AddRect(72, 600, 120, 60);
        content.Clip();
        content.ShadingFill(shading);
        content.RestoreGraphicsState();
        content.SetNonStrokingColor(0f, 0f, 0f);
        content.AddRect(105, 618, 54, 24);
        content.Fill();
        return document;
    }

    private static PDDocument CreateComplexClippedShadingArtworkDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDFont font = new PDType1Font(PDType1Font.FontName.HELVETICA);
        COSDictionary functionDictionary = new();
        functionDictionary.SetInt(COSName.FUNCTION_TYPE, 2);
        functionDictionary.SetItem(COSName.DOMAIN, COSArray.Of(0f, 1f));
        functionDictionary.SetItem(COSName.C0, COSArray.Of(0.15f, 0.55f, 0.9f));
        functionDictionary.SetItem(COSName.C1, COSArray.Of(0.5f, 0.85f, 0.2f));
        functionDictionary.SetFloat(COSName.N, 1f);
        PDShadingType2 shading = new(new COSDictionary());
        shading.SetShadingType(PDShading.SHADING_TYPE2);
        shading.SetColorSpace(PDDeviceRGB.Instance);
        shading.SetCoords(COSArray.Of(72f, 630f, 192f, 630f));
        shading.SetFunction(new PDFunctionType2(functionDictionary));

        using PDPageContentStream content = new(document, page);
        content.SetNonStrokingColor(0.85f, 0.9f, 0.95f);
        content.AddRect(72, 600, 120, 60);
        content.Fill();
        content.SaveGraphicsState();
        content.MoveTo(72, 600);
        content.LineTo(192, 600);
        content.LineTo(192, 660);
        content.LineTo(150, 640);
        content.LineTo(108, 660);
        content.LineTo(72, 640);
        content.ClosePath();
        content.Clip();
        content.ShadingFill(shading);
        content.RestoreGraphicsState();
        content.SetNonStrokingColor(0f, 0f, 0f);
        content.AddRect(105, 618, 54, 24);
        content.Fill();
        WriteCompositeFixtureLine(
            content,
            font,
            "Selectable clipped artwork",
            78,
            620,
            9);
        return document;
    }

    private static PDDocument CreateShapeAlphaArtworkDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDFont font = new PDType1Font(PDType1Font.FontName.HELVETICA);
        PDExtendedGraphicsState shapeAlpha = new();
        shapeAlpha.SetAlphaSourceFlag(true);
        shapeAlpha.SetNonStrokingAlphaConstant(0.75f);
        shapeAlpha.SetBlendMode(BlendMode.MULTIPLY);
        using PDPageContentStream content = new(document, page);
        content.SetNonStrokingColor(0.15f, 0.55f, 0.9f);
        content.AddRect(72, 600, 120, 60);
        content.Fill();
        content.SaveGraphicsState();
        content.SetGraphicsStateParameters(shapeAlpha);
        content.SetNonStrokingColor(0f, 0f, 0f);
        content.AddRect(72, 600, 120, 60);
        content.Fill();
        content.RestoreGraphicsState();
        content.SetNonStrokingColor(0f, 0f, 0f);
        WriteCompositeFixtureLine(
            content,
            font,
            "Selectable outside artwork",
            72,
            700,
            12);
        WriteCompositeFixtureLine(
            content,
            font,
            "Selectable artwork label",
            78,
            620,
            9);
        return document;
    }

    private static PDDocument CreateTaggedGraphicBackdropDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDImageXObject backdrop = LosslessFactory.CreateFromRawData(
            document,
            [10, 38, 78],
            1,
            1,
            8,
            3);
        PDFont font = new PDType1Font(PDType1Font.FontName.HELVETICA_BOLD);
        using PDPageContentStream content = new(document, page);
        content.DrawImage(backdrop, 0, 92, 612, 700);
        content.SetNonStrokingColor(1f, 1f, 1f);
        WriteCompositeFixtureLine(content, font, "Tagged graphic cover", 54, 700, 28);
        WriteCompositeFixtureLine(content, font, "Selectable authored subtitle", 180, 610, 18);
        WriteCompositeFixtureLine(content, font, "2026", 280, 540, 16);
        return document;
    }

    private static PDDocument CreateIndexedDeviceNOverprintDocument(
        bool imageOverprint,
        IReadOnlyList<string> imageColorants,
        int placementCount = 1,
        IReadOnlyList<float>? underpaintProcessComponents = null,
        string? underpaintSpotColorant = null,
        float underpaintInset = 0f)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDDeviceN deviceN = new(
            imageColorants.ToList(),
            PDDeviceRGB.Instance,
            CreateType4Function("{ pop }", imageColorants.Count, 3));
        byte[] lookup = new byte[imageColorants.Count];
        Array.Fill(lookup, (byte)255);
        PDIndexed indexed = PDIndexed.Create(deviceN, 0, lookup);

        PDStream imageStream = new(document);
        using (Stream output = imageStream.CreateOutputStream())
        {
            output.WriteByte(0);
        }

        COSStream imageDictionary = imageStream.GetCOSObject();
        imageDictionary.SetInt(COSName.WIDTH, 1);
        imageDictionary.SetInt(COSName.HEIGHT, 1);
        imageDictionary.SetInt(COSName.BITS_PER_COMPONENT, 8);
        imageDictionary.SetItem(COSName.COLORSPACE, indexed.GetCOSObject());
        PDImageXObject image = new(imageStream, null);

        PDExtendedGraphicsState graphicsState = new();
        graphicsState.SetNonStrokingOverprintControl(imageOverprint);
        PDSeparation? underpaintSpot = underpaintSpotColorant is null
            ? null
            : new PDSeparation(
                underpaintSpotColorant,
                PDDeviceCMYK.Instance,
                CreateType4Function("{ pop 0.5 0 1 0 }", 1, 4));
        using (PDPageContentStream content = new(document, page))
        {
            for (int index = 0; index < placementCount; index++)
            {
                if (underpaintSpot is not null)
                {
                    content.SetNonStrokingColor(new PDColor([1f], underpaintSpot));
                }
                else if (underpaintProcessComponents is null)
                {
                    content.SetNonStrokingColor(0f, 0f, 1f, 0f);
                }
                else
                {
                    content.SetNonStrokingColor(new PDColor(
                        underpaintProcessComponents.ToArray(),
                        PDDeviceCMYK.Instance));
                }

                content.AddRect(
                    10 + index * 30 + underpaintInset,
                    10 + underpaintInset,
                    20 - (2 * underpaintInset),
                    20 - (2 * underpaintInset));
                content.Fill();
            }

            content.SetGraphicsStateParameters(graphicsState);
            for (int index = 0; index < placementCount; index++)
            {
                content.DrawImage(image, 10 + index * 30, 10, 20, 20);
            }
        }

        return document;
    }

    private static PDImageXObject CreateRawImage(
        PDDocument document,
        int width,
        int height,
        int bitsPerComponent,
        PDColorSpace colorSpace,
        byte[] samples)
    {
        PDStream imageStream = new(document);
        using (Stream output = imageStream.CreateOutputStream())
        {
            output.Write(samples);
        }

        COSStream imageDictionary = imageStream.GetCOSObject();
        imageDictionary.SetInt(COSName.WIDTH, width);
        imageDictionary.SetInt(COSName.HEIGHT, height);
        imageDictionary.SetInt(COSName.BITS_PER_COMPONENT, bitsPerComponent);
        imageDictionary.SetItem(COSName.COLORSPACE, colorSpace.GetCOSObject());
        return new PDImageXObject(imageStream, null);
    }

    private static PDDocument CreateUniformIndexedDeviceNClipOverprintDocument(
        List<string>? colorants = null,
        byte[]? lookup = null)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        colorants ??= ["Cyan", "None", "None", "None"];
        lookup ??= [255, 0, 0, 0];
        PDDeviceN deviceN = new(
            colorants,
            PDDeviceCMYK.Instance,
            CreateType4Function("{ pop pop pop pop 1 0 0 0 }", 4, 4));
        PDIndexed indexed = PDIndexed.Create(deviceN, 0, lookup);
        PDStream imageStream = new(document);
        using (Stream output = imageStream.CreateOutputStream())
        {
            output.WriteByte(0);
        }

        COSStream imageDictionary = imageStream.GetCOSObject();
        imageDictionary.SetInt(COSName.WIDTH, 1);
        imageDictionary.SetInt(COSName.HEIGHT, 1);
        imageDictionary.SetInt(COSName.BITS_PER_COMPONENT, 8);
        imageDictionary.SetItem(COSName.COLORSPACE, indexed.GetCOSObject());
        PDImageXObject image = new(imageStream, null);

        PDExtendedGraphicsState overprint = new();
        overprint.SetNonStrokingOverprintControl(true);
        overprint.SetOverprintMode(1);
        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(0f, 0f, 0f, 1f);
            content.AddRect(10, 10, 20, 20);
            content.Fill();
            content.SaveGraphicsState();
            content.AddRect(10, 10, 20, 20);
            content.Clip();
            content.SetGraphicsStateParameters(overprint);
            content.DrawImage(image, 10, 10, 20, 20);
            content.RestoreGraphicsState();
        }

        return document;
    }

    private static PDDocument CreateSeparationStencilOverprintDocument(bool spotOnTop)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDSeparation spot = new(
            "GWG Green",
            PDDeviceCMYK.Instance,
            CreateType4Function(
                spotOnTop ? "{ pop 0.005 0 0.01 0 }" : "{ pop 0.5 0 1 0 }",
                1,
                4));
        PDColor spotColor = new([1f], spot);
        PDColor processColor = new(
            spotOnTop ? [0.5f, 0f, 1f, 0f] : [0.005f, 0f, 0.01f, 0f],
            PDDeviceCMYK.Instance);

        PDStream imageStream = new(document);
        using (Stream output = imageStream.CreateOutputStream())
        {
            output.WriteByte(0);
        }

        COSStream imageDictionary = imageStream.GetCOSObject();
        imageDictionary.SetInt(COSName.WIDTH, 1);
        imageDictionary.SetInt(COSName.HEIGHT, 1);
        imageDictionary.SetInt(COSName.BITS_PER_COMPONENT, 1);
        imageDictionary.SetBoolean(COSName.IMAGE_MASK, true);
        PDImageXObject stencil = new(imageStream, null);

        PDExtendedGraphicsState overprint = new();
        overprint.SetNonStrokingOverprintControl(true);
        overprint.SetOverprintMode(1);
        using (PDPageContentStream content = new(document, page))
        {
            content.SetNonStrokingColor(spotOnTop ? processColor : spotColor);
            content.AddRect(10, 10, 20, 20);
            content.Fill();
            content.SetGraphicsStateParameters(overprint);
            content.SetNonStrokingColor(spotOnTop ? spotColor : processColor);
            content.DrawImage(stencil, 12, 12, 16, 16);
        }

        return document;
    }

    private static PDDocument CreateFormScopedClipDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDFormXObject form = new(new PDStream(document));
        form.SetBBox(new PDRectangle(0, 0, 100, 100));
        using (PDFormContentStream content = new(form))
        {
            content.SaveGraphicsState();
            content.AddRect(0, 0, 20, 20);
            content.Clip();
            content.SetNonStrokingColor(1f, 0f, 0f);
            content.AddRect(0, 0, 20, 20);
            content.Fill();
            content.RestoreGraphicsState();
            content.SetNonStrokingColor(0f, 0f, 1f);
            content.AddRect(60, 60, 20, 20);
            content.Fill();
        }

        using PDPageContentStream pageContent = new(document, page);
        pageContent.DrawForm(form);
        return document;
    }

    private static PDDocument CreateNestedLateClipDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDImageXObject tile = LosslessFactory.CreateFromRawData(
            document,
            [0, 255, 255],
            1,
            1,
            8,
            3);

        PDFormXObject inner = new(new PDStream(document));
        inner.SetBBox(new PDRectangle(0, 0, 100, 100));
        PDResources innerResources = new();
        COSName tileName = innerResources.Add(tile, "Im");
        inner.SetResources(innerResources);
        using (Stream content = inner.GetContentStream().CreateOutputStream())
        {
            content.Write(Encoding.ASCII.GetBytes(FormattableString.Invariant($"""
                0 0 1 rg
                10 45 80 10 re
                f
                10 10 m
                90 10 l
                10 90 l
                h
                W
                n
                0 1 1 rg
                10 10 80 80 re
                f
                q
                80 0 0 80 10 10 cm
                /{tileName.GetName()} Do
                Q
                """)));
        }

        PDFormXObject outer = new(new PDStream(document));
        outer.SetBBox(new PDRectangle(0, 0, 100, 100));
        using (PDFormContentStream content = new(outer))
        {
            content.DrawForm(inner);
        }

        using PDPageContentStream pageContent = new(document, page);
        pageContent.DrawForm(outer);
        return document;
    }

    private static PDFunctionType4 CreateType4Function(
        string functionText,
        int inputComponents,
        int outputComponents)
    {
        COSStream stream = new();
        stream.SetInt(COSName.FUNCTION_TYPE, 4);
        stream.SetItem(COSName.DOMAIN, COSArray.Of(Enumerable.Repeat(new[] { 0f, 1f }, inputComponents).SelectMany(x => x).ToArray()));
        stream.SetItem(COSName.RANGE, COSArray.Of(Enumerable.Repeat(new[] { 0f, 1f }, outputComponents).SelectMany(x => x).ToArray()));
        using (Stream output = stream.CreateOutputStream())
        {
            output.Write(Encoding.ASCII.GetBytes(functionText));
        }

        return new PDFunctionType4(stream);
    }

    private static PDDocument CreateCompactTransparencyGroupDocument(bool knockout, bool isolated)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDTransparencyGroup group = new(new PDStream(document));
        group.SetBBox(new PDRectangle(0, 0, 40, 40));
        PDTransparencyGroupAttributes attributes = new();
        attributes.GetCOSObject().SetBoolean(COSName.K, knockout);
        attributes.GetCOSObject().SetBoolean(COSName.GetPDFName("I"), isolated);
        group.SetGroup(attributes);
        using (Stream formContent = group.GetContentStream().CreateOutputStream())
        {
            formContent.Write(Encoding.ASCII.GetBytes("1 0 0 rg\n0 0 40 40 re\nf\n"));
        }

        using PDPageContentStream pageContent = new(document, page);
        pageContent.SaveGraphicsState();
        pageContent.Transform(new Matrix(1, 0, 0, 1, 100, 300));
        pageContent.DrawForm(group);
        pageContent.RestoreGraphicsState();
        return document;
    }

    private static PDDocument CreateSoftMaskedTransparencyGroupDocument(string subtype, bool includeText)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDTransparencyGroup mask = new(new PDStream(document));
        mask.SetBBox(new PDRectangle(0, 0, includeText ? 120 : 40, 40));
        mask.SetGroup(new PDTransparencyGroupAttributes());
        using (PDPageContentStream maskContent = new(document, mask))
        {
            maskContent.SetNonStrokingColor(0.55f);
            maskContent.AddRect(0, 0, includeText ? 120 : 40, 40);
            maskContent.Fill();
        }

        COSDictionary softMaskDictionary = new();
        softMaskDictionary.SetItem(COSName.GetPDFName("S"), COSName.GetPDFName(subtype));
        softMaskDictionary.SetItem(COSName.GetPDFName("G"), mask);
        PDExtendedGraphicsState maskedState = new();
        maskedState.SetSoftMask(new PDSoftMask(softMaskDictionary));

        PDTransparencyGroup content = new(new PDStream(document));
        content.SetBBox(new PDRectangle(0, 0, includeText ? 120 : 40, 40));
        content.SetGroup(new PDTransparencyGroupAttributes());
        if (includeText)
        {
            SetOutlineFreeType3Text(content);
        }
        else
        {
            using PDPageContentStream groupContent = new(document, content);
            groupContent.SetNonStrokingColor(1f, 0f, 0f);
            groupContent.AddRect(0, 0, 40, 40);
            groupContent.Fill();
        }

        using PDPageContentStream pageContent = new(document, page);
        pageContent.SaveGraphicsState();
        pageContent.SetGraphicsStateParameters(maskedState);
        pageContent.Transform(new Matrix(1, 0, 0, 1, 100, 300));
        pageContent.DrawForm(content);
        pageContent.RestoreGraphicsState();
        if (includeText)
        {
            pageContent.BeginText();
            pageContent.SetFont(new PDType1Font(PDType1Font.FontName.HELVETICA), 12);
            pageContent.NewLineAtOffset(100, 200);
            pageContent.ShowText("Selectable outside");
            pageContent.EndText();
        }

        return document;
    }

    private static void SetOutlineFreeType3Text(PDTransparencyGroup content)
    {
        COSDictionary type3Font = new();
        type3Font.SetItem(COSName.TYPE, COSName.GetPDFName("Font"));
        type3Font.SetName(COSName.SUBTYPE, "Type3");
        type3Font.SetItem(COSName.GetPDFName("FontMatrix"), COSArray.Of(0.001f, 0f, 0f, 0.001f, 0f, 0f));
        type3Font.SetItem(COSName.GetPDFName("FontBBox"), COSArray.Of(0f, 0f, 500f, 700f));
        type3Font.SetInt(COSName.GetPDFName("FirstChar"), 65);
        type3Font.SetInt(COSName.GetPDFName("LastChar"), 83);
        type3Font.SetItem(
            COSName.GetPDFName("Widths"),
            COSArray.Of(Enumerable.Repeat(500f, 19).ToArray()));
        type3Font.SetName(COSName.GetPDFName("Encoding"), "WinAnsiEncoding");

        COSDictionary charProcs = new();
        foreach (char letter in "ADEKMS")
        {
            charProcs.SetItem(
                COSName.GetPDFName(letter.ToString()),
                CreateContentStream("""
                    500 0 0 0 500 700 d1
                    0 0 500 700 re
                    f
                    """));
        }

        type3Font.SetItem(COSName.GetPDFName("CharProcs"), charProcs);
        COSDictionary fonts = new();
        fonts.SetItem(COSName.GetPDFName("FMask"), type3Font);
        COSDictionary resources = new();
        resources.SetItem(COSName.GetPDFName("Font"), fonts);
        COSDictionary contentDictionary = content.GetCOSObject() ??
            throw new InvalidOperationException("Transparency group must have a COS dictionary.");
        contentDictionary.SetItem(COSName.RESOURCES, resources);
        using Stream output = content.GetContentStream().CreateOutputStream();
        output.Write(Encoding.ASCII.GetBytes("BT /FMask 20 Tf 2 10 Td (MASKED) Tj ET"));
    }

    private static PDDocument CreateImageMaskDocument(bool invertedDecode)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDStream stream = new(document);
        COSStream dictionary = stream.GetCOSObject();
        dictionary.SetInt(COSName.WIDTH, 2);
        dictionary.SetInt(COSName.HEIGHT, 1);
        dictionary.SetInt(COSName.BITS_PER_COMPONENT, 1);
        dictionary.SetBoolean(COSName.GetPDFName("ImageMask"), true);
        if (invertedDecode)
        {
            dictionary.SetItem(COSName.DECODE, COSArray.Of(1f, 0f));
        }

        using (Stream output = stream.CreateOutputStream())
        {
            output.WriteByte(0b0100_0000);
        }

        PDImageXObject image = new(stream, null);
        using PDPageContentStream content = new(document, page);
        content.SetNonStrokingColor(0.2f, 0.4f, 0.6f);
        content.DrawImage(image, 100, 300, 40, 20);
        return document;
    }

    private static PDDocument CreateCmykBlendResultIndicatorDocument(bool matchingResult)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDTransparencyGroup source = new(new PDStream(document));
        source.SetBBox(new PDRectangle(0, 0, 100, 100));
        source.SetGroup(new PDTransparencyGroupAttributes());
        using (PDPageContentStream sourceContent = new(document, source))
        {
            sourceContent.SetNonStrokingColor(0f, 0f, 0f, 0.66f);
            sourceContent.AddRect(0, 0, 100, 100);
            sourceContent.Fill();
        }

        PDTransparencyGroup outer = new(new PDStream(document));
        outer.SetBBox(new PDRectangle(0, 0, 100, 100));
        PDTransparencyGroupAttributes outerAttributes = new();
        outerAttributes.GetCOSObject().SetBoolean(COSName.GetPDFName("I"), true);
        outerAttributes.GetCOSObject().SetItem(COSName.CS, COSName.GetPDFName("DeviceCMYK"));
        outer.SetGroup(outerAttributes);
        using (PDPageContentStream outerContent = new(document, outer))
        {
            outerContent.SetNonStrokingColor(0.8f, 0.67f, 0.67f, 0.1f);
            outerContent.AddRect(0, 0, 100, 100);
            outerContent.Fill();

            PDExtendedGraphicsState blendState = new();
            blendState.SetBlendMode(BlendMode.HARD_LIGHT);
            outerContent.SaveGraphicsState();
            outerContent.SetGraphicsStateParameters(blendState);
            outerContent.DrawForm(source);
            outerContent.RestoreGraphicsState();

            outerContent.SetNonStrokingColor(0f, 0f, 0f, matchingResult ? 0.388f : 0.8f);
            AddDiagonalCross(outerContent);
            outerContent.Fill();
        }

        using PDPageContentStream pageContent = new(document, page);
        pageContent.SaveGraphicsState();
        pageContent.Transform(new Matrix(1, 0, 0, 1, 100, 300));
        pageContent.DrawForm(outer);
        pageContent.RestoreGraphicsState();
        return document;
    }

    private static PDDocument CreateSimpleDeviceCmykBlendDocument(
        bool knockout,
        bool isolated,
        bool complexSource = false)
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        PDTransparencyGroup source = new(new PDStream(document));
        source.SetBBox(new PDRectangle(0, 0, 100, 100));
        source.SetGroup(new PDTransparencyGroupAttributes());
        using (PDPageContentStream sourceContent = new(document, source))
        {
            sourceContent.SetNonStrokingColor(0f, 0f, 0f, 1f);
            sourceContent.AddRect(25, 25, 50, 50);
            sourceContent.Fill();
            if (complexSource)
            {
                sourceContent.AddRect(20, 20, 5, 5);
                sourceContent.Fill();
            }
        }

        PDTransparencyGroup outer = new(new PDStream(document));
        outer.SetBBox(new PDRectangle(0, 0, 100, 100));
        PDTransparencyGroupAttributes attributes = new();
        attributes.GetCOSObject().SetItem(COSName.CS, COSName.GetPDFName("DeviceCMYK"));
        attributes.GetCOSObject().SetBoolean(COSName.K, knockout);
        attributes.GetCOSObject().SetBoolean(COSName.GetPDFName("I"), isolated);
        outer.SetGroup(attributes);
        using (PDPageContentStream outerContent = new(document, outer))
        {
            outerContent.SetNonStrokingColor(0f, 1f, 0f, 0f);
            outerContent.SetStrokingColor(0f);
            outerContent.AddRect(0, 0, 100, 100);
            outerContent.FillAndStroke();

            PDExtendedGraphicsState blendState = new();
            blendState.SetBlendMode(BlendMode.DIFFERENCE);
            outerContent.SaveGraphicsState();
            outerContent.SetGraphicsStateParameters(blendState);
            outerContent.DrawForm(source);
            outerContent.RestoreGraphicsState();
        }

        using PDPageContentStream pageContent = new(document, page);
        pageContent.DrawForm(outer);
        return document;
    }

    private static void AddDiagonalCross(PDPageContentStream content)
    {
        (float X, float Y)[] points =
        [
            (20, 30), (30, 20), (50, 40), (70, 20),
            (80, 30), (60, 50), (80, 70), (70, 80),
            (50, 60), (30, 80), (20, 70), (40, 50),
        ];
        content.MoveTo(points[0].X, points[0].Y);
        foreach ((float x, float y) in points.Skip(1))
        {
            content.LineTo(x, y);
        }

        content.ClosePath();
    }

    private static PDDocument CreateMultipleCompactTransparencyGroupDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDTransparencyGroup group = new(new PDStream(document));
        group.SetBBox(new PDRectangle(0, 0, 40, 40));
        PDTransparencyGroupAttributes attributes = new();
        attributes.GetCOSObject().SetBoolean(COSName.K, true);
        group.SetGroup(attributes);
        using (Stream formContent = group.GetContentStream().CreateOutputStream())
        {
            formContent.Write(Encoding.ASCII.GetBytes("1 0 0 rg\n0 0 40 40 re\nf\n"));
        }

        using PDPageContentStream pageContent = new(document, page);
        foreach (float x in new[] { 100f, 200f })
        {
            pageContent.SaveGraphicsState();
            pageContent.Transform(new Matrix(1, 0, 0, 1, x, 300));
            pageContent.DrawForm(group);
            pageContent.RestoreGraphicsState();
        }

        return document;
    }

    private static PDDocument CreateLuminositySoftMaskedTextShadowDocument()
    {
        const string title = "Shadowed title";
        const float fontSize = 20f;
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);
        PDType1Font font = new(PDType1Font.FontName.HELVETICA_BOLD);
        float titleWidth = font.GetStringWidth(title) / 1000f * fontSize;

        PDTransparencyGroup maskGroup = new(new PDStream(document));
        maskGroup.SetBBox(new PDRectangle(0, 0, titleWidth + 12f, 26f));
        maskGroup.SetGroup(new PDTransparencyGroupAttributes());
        using (Stream maskContent = maskGroup.GetContentStream().CreateOutputStream())
        {
            maskContent.Write(Encoding.ASCII.GetBytes(FormattableString.Invariant(
                $"1 g\n0 0 {titleWidth + 12f:0.###} 26 re\nf\n")));
        }

        COSDictionary softMaskDictionary = new();
        softMaskDictionary.SetItem(COSName.GetPDFName("S"), COSName.GetPDFName("Luminosity"));
        softMaskDictionary.SetItem(COSName.GetPDFName("G"), maskGroup);
        PDSoftMask softMask = new(softMaskDictionary);

        PDTransparencyGroup shadowGroup = new(new PDStream(document));
        shadowGroup.SetBBox(new PDRectangle(0, 0, titleWidth + 12f, 26f));
        shadowGroup.SetGroup(new PDTransparencyGroupAttributes());
        using (Stream shadowContent = shadowGroup.GetContentStream().CreateOutputStream())
        {
            shadowContent.Write(Encoding.ASCII.GetBytes(FormattableString.Invariant(
                $"0 0 0 rg\n0 0 {titleWidth + 12f:0.###} 26 re\nf\n")));
        }

        PDExtendedGraphicsState shadowState = new();
        shadowState.SetSoftMask(softMask);
        shadowState.SetNonStrokingAlphaConstant(0.6f);
        using PDPageContentStream content = new(document, page);
        content.SaveGraphicsState();
        content.SetGraphicsStateParameters(shadowState);
        content.Transform(new Matrix(1, 0, 0, 1, 96, 692));
        content.DrawForm(shadowGroup);
        content.RestoreGraphicsState();
        content.BeginText();
        content.SetFont(font, fontSize);
        content.NewLineAtOffset(100, 700);
        content.ShowText(title);
        content.EndText();
        return document;
    }

    private static PDDocument CreateInlineImageDocument()
    {
        PDDocument document = new();
        PDPage page = new();
        document.AddPage(page);

        COSDictionary pageDictionary = (COSDictionary)page.GetCOSObject();
        pageDictionary.SetItem(COSName.CONTENTS, CreateInlineImageContentStream());
        return document;
    }

    private static COSStream CreateInlineImageContentStream()
    {
        COSStream stream = new();
        using Stream output = stream.CreateOutputStream();
        WriteLatin1(output, "q\n120 0 0 60 72 600 cm\nBI\n/W 2 /H 2 /BPC 8 /CS /RGB\nID\n");
        output.Write([
            255, 0, 0,
            0, 255, 0,
            0, 0, 255,
            255, 255, 255
        ]);
        WriteLatin1(output, "\nEI\nQ\n");
        return stream;
    }

    private static COSStream CreateContentStream(string contentStream)
    {
        COSStream stream = new();
        using Stream output = stream.CreateOutputStream();
        byte[] bytes = Encoding.Latin1.GetBytes(contentStream);
        output.Write(bytes, 0, bytes.Length);
        return stream;
    }

    private static PdfLayoutDocument CreateArabicVisualOrderLayout(float y)
    {
        const string visualText = "ةدحتملا ممألا ةموظنم";
        PdfLayoutRectangle pageBounds = new(0, 0, 300, 180);
        PdfLayoutColor black = new(0, 0, 0, 1, "DeviceRGB");
        List<PdfTextGlyph> glyphs = [];
        float x = 40f;
        foreach (Rune rune in visualText.EnumerateRunes())
        {
            float width = Rune.IsWhiteSpace(rune) ? 4f : 7f;
            glyphs.Add(new PdfTextGlyph(
                rune.ToString(),
                "NotoNaskhArabic",
                12f,
                0f,
                new PdfLayoutRectangle(x, y, width, 10f),
                black)
            {
                UsesBrowserFontAsset = true
            });
            x += width;
        }

        PdfLayoutRectangle bounds = new(40f, y, x - 40f, 10f);
        PdfTextRun run = new(visualText, "NotoNaskhArabic", 12f, 0f, bounds, black, glyphs);
        PdfTextLine line = new(visualText, bounds, [run]);
        PdfLayoutPage page = new(
            1,
            pageBounds,
            pageBounds,
            pageBounds.Width,
            pageBounds.Height,
            0,
            glyphs,
            [run],
            [line],
            [new PdfTextBlock(visualText, bounds, [line])],
            [],
            [],
            [],
            [],
            [],
            []);
        return new PdfLayoutDocument([page], []);
    }

    private static COSStream CreateBinaryStream(PDDocument document, byte[] data)
    {
        COSStream stream = new PDStream(document).GetCOSObject();
        using Stream output = stream.CreateOutputStream();
        output.Write(data);
        return stream;
    }

    private static COSDictionary CreateDefaultResourcesDictionary()
    {
        COSDictionary fonts = new();
        fonts.SetItem(COSName.GetPDFName("F1"), CreateType1FontDictionary("Helvetica"));
        fonts.SetItem(COSName.GetPDFName("F2"), CreateType1FontDictionary("Helvetica-Oblique"));

        COSDictionary resources = new();
        resources.SetItem(COSName.GetPDFName("Font"), fonts);
        return resources;
    }

    private static COSDictionary CreateType1FontDictionary(string baseFont)
    {
        COSDictionary fontDictionary = new();
        fontDictionary.SetItem(COSName.TYPE, COSName.GetPDFName("Font"));
        fontDictionary.SetItem(COSName.GetPDFName("Subtype"), COSName.GetPDFName("Type1"));
        fontDictionary.SetItem(COSName.GetPDFName("BaseFont"), COSName.GetPDFName(baseFont));
        return fontDictionary;
    }

    private static void WriteLatin1(Stream stream, string value)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(value);
        stream.Write(bytes, 0, bytes.Length);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pdfbox-net-html-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
