#!/usr/bin/env bash
set -euo pipefail
rm -rf TestResults coverage-report
dotnet test HookOps.sln --collect:"XPlat Code Coverage" --settings coverlet.runsettings --results-directory TestResults
dotnet tool restore
dotnet reportgenerator -reports:"TestResults/**/coverage.cobertura.xml" -targetdir:coverage-report -reporttypes:"TextSummary;Cobertura"
line_coverage=$(awk -F': ' '/Line coverage:/{gsub("%", "", $2); print $2}' coverage-report/Summary.txt)
echo "Line coverage: ${line_coverage}%"
awk -v actual="$line_coverage" 'BEGIN { if (actual + 0 < 90) { print "Coverage must be at least 90%."; exit 1 } }'
