# 0003 – i18n mit Transloco

Status: angenommen (2026-11-25)

## Kontext
Die Sprache muss zur Laufzeit umschaltbar sein. `@angular/localize` übersetzt zur Build-Zeit.

## Entscheidung
Verwendet wird `@jsverse/transloco` 8.4 (Peer-Abhängigkeit `@angular/core >=16`).

## Konsequenzen
- Zusätzliche Abhängigkeit.
- Die Verträglichkeit mit Angular 22 wird in Plan 2 durch Build und Tests belegt. Gelingt das nicht, wird dieses ADR ersetzt.
