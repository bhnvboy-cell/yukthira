using System.Text;
using System.Text.Json;

namespace YuktiraERP.Infrastructure.Services;

public record PayrollPackInput(string EmployeeCode, decimal BasicPay, decimal Allowances, bool IsCitizen = true, decimal RetroAdjustment = 0m);
public record PayrollPackOutput(string CountryCode, string EmployeeCode, decimal GrossPay, decimal EmployeeDeductions, decimal EmployerContributions, decimal NetPay, string StatutoryBreakdownJson);

public interface IPayrollCountryPack
{
    string CountryCode { get; }
    PayrollPackOutput Calculate(PayrollPackInput input);
    string GenerateBankTransferFile(string period, IEnumerable<PayrollPackOutput> runs);
}

public class IndiaPayrollCountryPack : IPayrollCountryPack
{
    public string CountryCode => "IN";

    public PayrollPackOutput Calculate(PayrollPackInput input)
    {
        var gross = input.BasicPay + input.Allowances + input.RetroAdjustment;
        var pfEmp = Math.Round(input.BasicPay * 0.12m, 2, MidpointRounding.AwayFromZero);
        var pfEr = pfEmp;
        var esiEmp = gross <= 21000m ? Math.Round(gross * 0.0075m, 2, MidpointRounding.AwayFromZero) : 0m;
        var esiEr = gross <= 21000m ? Math.Round(gross * 0.0325m, 2, MidpointRounding.AwayFromZero) : 0m;
        var pt = gross > 15000m ? 200m : 0m;
        var tds = gross > 50000m ? Math.Round((gross - 50000m) * 0.10m, 2, MidpointRounding.AwayFromZero) : 0m;

        var empDed = pfEmp + esiEmp + pt + tds;
        var erContrib = pfEr + esiEr;
        var net = Math.Max(0m, gross - empDed);
        var json = JsonSerializer.Serialize(new { pfEmp, pfEr, esiEmp, esiEr, pt, tds });

        return new PayrollPackOutput(CountryCode, input.EmployeeCode, gross, empDed, erContrib, net, json);
    }

    public string GenerateBankTransferFile(string period, IEnumerable<PayrollPackOutput> runs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Country,Period,EmployeeCode,GrossPay,Deductions,NetPay");
        foreach (var r in runs)
            sb.AppendLine($"IN,{period},{r.EmployeeCode},{r.GrossPay:0.00},{r.EmployeeDeductions:0.00},{r.NetPay:0.00}");
        return sb.ToString();
    }
}

public class KsaPayrollCountryPack : IPayrollCountryPack
{
    public string CountryCode => "SA";

    public PayrollPackOutput Calculate(PayrollPackInput input)
    {
        var gross = input.BasicPay + input.Allowances + input.RetroAdjustment;
        var gosiBase = Math.Min(45000m, input.BasicPay + input.Allowances);
        var gosiEmp = input.IsCitizen ? Math.Round(gosiBase * 0.0975m, 2, MidpointRounding.AwayFromZero) : 0m;
        var gosiEr = input.IsCitizen
            ? Math.Round(gosiBase * 0.1175m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(gosiBase * 0.0200m, 2, MidpointRounding.AwayFromZero);

        var net = Math.Max(0m, gross - gosiEmp);
        var json = JsonSerializer.Serialize(new { gosiEmp, gosiEr, isSaudiNational = input.IsCitizen });
        return new PayrollPackOutput(CountryCode, input.EmployeeCode, gross, gosiEmp, gosiEr, net, json);
    }

    public string GenerateBankTransferFile(string period, IEnumerable<PayrollPackOutput> runs)
    {
        // KSA Wage Protection System (WPS) SIF-style record format
        var sb = new StringBuilder();
        sb.AppendLine($"EDR_HEADER|SA_WPS|{period}|{DateTime.UtcNow:yyyyMMdd}");
        foreach (var r in runs)
            sb.AppendLine($"EDR|{r.EmployeeCode}|SAR|{r.BasicPlusAllowancesPlaceholder(r.GrossPay):0.00}|{r.EmployeeDeductions:0.00}|{r.NetPay:0.00}");
        return sb.ToString();
    }
}

internal static class PayrollPackExtensions
{
    internal static decimal BasicPlusAllowancesPlaceholder(this PayrollPackOutput _, decimal gross) => gross;
}

public class GenericPayrollCountryPack : IPayrollCountryPack
{
    public string CountryCode => "GENERIC";

    public PayrollPackOutput Calculate(PayrollPackInput input)
    {
        var gross = input.BasicPay + input.Allowances + input.RetroAdjustment;
        var incomeTax = Math.Round(gross * 0.15m, 2, MidpointRounding.AwayFromZero);
        var socialEmp = Math.Round(gross * 0.05m, 2, MidpointRounding.AwayFromZero);
        var socialEr = Math.Round(gross * 0.07m, 2, MidpointRounding.AwayFromZero);
        var ded = incomeTax + socialEmp;
        var net = Math.Max(0m, gross - ded);
        var json = JsonSerializer.Serialize(new { incomeTax, socialEmp, socialEr });
        return new PayrollPackOutput(CountryCode, input.EmployeeCode, gross, ded, socialEr, net, json);
    }

    public string GenerateBankTransferFile(string period, IEnumerable<PayrollPackOutput> runs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Country,Period,EmployeeCode,NetPay");
        foreach (var r in runs)
            sb.AppendLine($"GENERIC,{period},{r.EmployeeCode},{r.NetPay:0.00}");
        return sb.ToString();
    }
}
