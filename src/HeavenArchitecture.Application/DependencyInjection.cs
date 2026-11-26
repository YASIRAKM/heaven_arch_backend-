using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.AssetsAndExpenses;
using HeavenArchitecture.Application.Features.Attendance;
using HeavenArchitecture.Application.Features.Audit;
using HeavenArchitecture.Application.Features.Auth;
using HeavenArchitecture.Application.Features.BusinessSettings;
using HeavenArchitecture.Application.Features.Captures;
using HeavenArchitecture.Application.Features.Cashbook;
using HeavenArchitecture.Application.Features.Clients;
using HeavenArchitecture.Application.Features.Employees;
using HeavenArchitecture.Application.Features.Exports;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Features.MaterialBills;
using HeavenArchitecture.Application.Features.Payroll;
using HeavenArchitecture.Application.Features.Projects;
using HeavenArchitecture.Application.Features.Quotations;
using HeavenArchitecture.Application.Features.Reports;
using HeavenArchitecture.Application.Features.Settlements;
using HeavenArchitecture.Application.Features.Vehicles;
using HeavenArchitecture.Application.Features.Vendors;
using HeavenArchitecture.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace HeavenArchitecture.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        // Cross-cutting
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<DocumentNumberService>();
        services.AddScoped<BusinessContext>();
        services.AddScoped<LedgerPostingService>();
        services.AddScoped<ProjectAccessService>();

        // Features
        services.AddScoped<AuthService>();
        services.AddScoped<BusinessService>();
        services.AddScoped<ClientService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<QuotationService>();
        services.AddScoped<VendorService>();
        services.AddScoped<MaterialBillService>();
        services.AddScoped<CashbookService>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<AttendanceService>();
        services.AddScoped<PayrollService>();
        services.AddScoped<VehicleService>();
        services.AddScoped<AssetExpenseService>();
        services.AddScoped<SettlementService>();
        services.AddScoped<AttachmentService>();
        services.AddScoped<CaptureService>();
        services.AddScoped<ReportService>();
        services.AddScoped<ExportService>();
        services.AddScoped<AuditQueryService>();

        return services;
    }
}
