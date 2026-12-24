#!/usr/bin/env bash
set -euo pipefail
for file in /scripts/ssms_scripts.sql /scripts/platform_features_upgrade.sql /scripts/advanced_features_upgrade.sql /scripts/enterprise_features_upgrade.sql; do
  /opt/mssql-tools18/bin/sqlcmd -S sqlserver,1433 -U sa -P "$MSSQL_SA_PASSWORD" -C -b -i "$file"
done
