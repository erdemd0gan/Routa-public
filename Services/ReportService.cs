using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ScottPlot;
using System;
using System.Collections.Generic;
using System.Linq;
using Routa.Data;
using Routa.DTOs;
using Routa.Models;
using Routa.Services;
using Colors = QuestPDF.Helpers.Colors;
using Fonts = QuestPDF.Helpers.Fonts;

public class ReportService : IReportService
{
    public ReportService()
    {
        // QuestPDF ücretsiz kullanım lisans ayarı (Bunu uygulamanın başında bir kez yapman yeterlidir)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GenerateDashboardPdf(AnalyticsDashboardDto data, bool allUsers = false)
    {
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(11).FontFamily(Fonts.Arial));

                page.Header().Element(x => ComposeHeader(x, allUsers));
                page.Content().Element(x => ComposeContent(x, data, allUsers));
                page.Footer().Element(ComposeFooter);
            });
        });

        return document.GeneratePdf();
    }

    // ── PDF Parçaları ────────────────────────────────────────────────────────

    private void ComposeHeader(IContainer container, bool allUsers)
    {
        string title = allUsers ? "Genel Sistem İstatistik Raporu" : "Kişisel İstatistik Raporu";

        container.Row(row =>
        {
            row.RelativeItem().Column(column =>
            {
                column.Item().Text(title).FontSize(20).SemiBold().FontColor(Colors.Blue.Darken2);
                column.Item().Text($"Oluşturulma Tarihi: {DateTime.Now:dd.MM.yyyy HH:mm}").FontSize(10).FontColor(Colors.Grey.Medium);
            });
        });
    }

    private void ComposeContent(IContainer container, AnalyticsDashboardDto data, bool allUsers)
    {
        string description = allUsers 
            ? "Sistemdeki tüm kullanıcıların hareketliliğini gösteren genel grafik ve istatistik tabloları aşağıda sunulmuştur." 
            : "Sistemdeki kişisel hareketliliğinizi gösteren günlük grafik ve istatistik tabloları aşağıda sunulmuştur.";

        container.PaddingVertical(1, Unit.Centimetre).Column(column =>
        {
            column.Spacing(20);

            // 1. Özet Bilgi (Dinamik Metin)
            column.Item().Text(description).FontSize(12);

            // 2. Trend Grafiğini Çiz ve Ekle
            var trendChartBytes = CreateTrendChart(data.DailyTrend);
            column.Item().Image(trendChartBytes);

            column.Item().LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

            // 3. Kategori İstatistikleri Tablosu
            column.Item().Text("En Çok Tercih Edilen Kategoriler").FontSize(14).SemiBold();
            column.Item().Element(c => ComposeCategoryTable(c, data.CategoryStats));

            column.Item().LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

            // 4. İlçe İstatistikleri Tablosu
            column.Item().Text("\n\n\n\nEn Çok Etkileşim Alınan İlçeler").FontSize(14).SemiBold();
            column.Item().Element(c => ComposeDistrictTable(c, data.DistrictStats));

            column.Item().LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

            // 5. İlçe - Kategori Dağılımı Tablosu
            column.Item().Text("Hangi İlçede Hangi Kategori Kullanıldı?").FontSize(14).SemiBold();
            column.Item().Element(c => ComposeCategoryDistrictTable(c, data.CategoryDistrict));
        });
    }

    private void ComposeFooter(IContainer container)
    {
        container.AlignCenter().Text(x =>
        {
            x.Span("Sayfa ");
            x.CurrentPageNumber();
            x.Span(" / ");
            x.TotalPages();
        });
    }

    // ── Tablo Oluşturma Metotları (QuestPDF) ────────────────────────────────

    private void ComposeCategoryTable(IContainer container, IReadOnlyList<CategoryStatDto> categories)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(40); // Sıra No
                columns.RelativeColumn();   // Kategori
                columns.RelativeColumn();   // Favori
                columns.RelativeColumn();   // Rota
            });

            table.Header(header =>
            {
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("#").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Kategori").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Favoriler").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Rotalar").SemiBold();
            });

            for (int i = 0; i < categories.Count; i++)
            {
                var c = categories[i];
                var color = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten4;

                table.Cell().Background(color).PaddingVertical(5).Text((i + 1).ToString());
                table.Cell().Background(color).PaddingVertical(5).Text(c.Category);
                table.Cell().Background(color).PaddingVertical(5).Text(c.FavoriteCount.ToString());
                table.Cell().Background(color).PaddingVertical(5).Text(c.RouteCount.ToString());
            }
        });
    }

    private void ComposeDistrictTable(IContainer container, IReadOnlyList<DistrictStatDto> districts)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(40);
                columns.RelativeColumn();   
                columns.RelativeColumn();   
                columns.RelativeColumn();   
            });

            table.Header(header =>
            {
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("#").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("İlçe").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Favoriler").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Rotalar").SemiBold();
            });

            for (int i = 0; i < districts.Count; i++)
            {
                var d = districts[i];
                var color = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten4;

                table.Cell().Background(color).PaddingVertical(5).Text((i + 1).ToString());
                table.Cell().Background(color).PaddingVertical(5).Text(d.District);
                table.Cell().Background(color).PaddingVertical(5).Text(d.FavoriteCount.ToString());
                table.Cell().Background(color).PaddingVertical(5).Text(d.RouteCount.ToString());
            }
        });
    }

    private void ComposeCategoryDistrictTable(IContainer container, IReadOnlyList<CategoryDistrictDto> items)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(40);
                columns.RelativeColumn();   // İlçe
                columns.RelativeColumn();   // Kategori
                columns.RelativeColumn();   // Sayı
            });

            table.Header(header =>
            {
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("#").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("İlçe").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Kategori").SemiBold();
                header.Cell().BorderBottom(1).BorderColor(Colors.Black).PaddingBottom(5).Text("Etkileşim").SemiBold();
            });

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var color = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten4;

                table.Cell().Background(color).PaddingVertical(5).Text((i + 1).ToString());
                table.Cell().Background(color).PaddingVertical(5).Text(item.District);
                table.Cell().Background(color).PaddingVertical(5).Text(item.Category);
                table.Cell().Background(color).PaddingVertical(5).Text(item.Count.ToString());
            }
        });
    }

    // ── Grafik Çizimi (ScottPlot 5) ──────────────────────────────────────────

    private byte[] CreateTrendChart(IReadOnlyList<DailyTrendDto> trends)
    {
        var plt = new ScottPlot.Plot();

        double[] xs = trends.Select(t => DateTime.Parse(t.Date).ToOADate()).ToArray();
        double[] favs = trends.Select(t => (double)t.Favorites).ToArray();
        double[] routes = trends.Select(t => (double)t.Routes).ToArray();

        var favLine = plt.Add.Scatter(xs, favs);
        favLine.LegendText = "Favoriler";
        favLine.Color = ScottPlot.Color.FromHex("#FF9999");
        favLine.LineWidth = 3;

        var routeLine = plt.Add.Scatter(xs, routes);
        routeLine.LegendText = "Rotalar";
        routeLine.Color = ScottPlot.Color.FromHex("#66B3FF");
        routeLine.LineWidth = 3;

        plt.Axes.DateTimeTicksBottom();
        
        plt.ShowLegend();
        plt.Title("Favori ve Rota Trendi");
        plt.YLabel("İşlem Sayısı");

        return plt.GetImageBytes(600, 300, ScottPlot.ImageFormat.Png);
    }
}