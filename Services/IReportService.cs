using System.Threading.Tasks;
using Routa.DTOs;

namespace Routa.Services;

public interface IReportService
{
    byte[] GenerateDashboardPdf(AnalyticsDashboardDto data, bool allUsers = false);
}