using App.Application.Abstractions;

namespace App.Application.Features.Account;

/// <summary>Bewusst nur Anzahl und Alter: Die Ausgabe darf keine Adressen oder Kennungen enthalten.</summary>
public static class DeletionCheck
{
    public static (bool Healthy, IReadOnlyList<string> Lines) Evaluate(DeletionReport report) =>
        report.Overdue.Count == 0
            ? (true, [$"Löschungen in Ordnung. Vorgemerkt: {report.Pending}."])
            : (false, [$"Überfällige Löschungen: {report.Overdue.Count}, älteste {(int)report.Overdue.Max().TotalMinutes} min"]);
}
