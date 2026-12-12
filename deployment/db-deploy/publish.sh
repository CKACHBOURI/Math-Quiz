#!/usr/bin/env sh
# Publie le DACPAC. Bloque toute modification pouvant entraîner une perte de données.
set -eu
: "${SQL_SERVER:?SQL_SERVER manquant}"
: "${SQL_DATABASE:?SQL_DATABASE manquant}"
: "${SQL_USER:?SQL_USER manquant}"
: "${SQL_PASSWORD:?SQL_PASSWORD manquant}"

sqlpackage /Action:Publish \
  /SourceFile:/dacpac/MathQuest.Database.dacpac \
  /TargetServerName:"$SQL_SERVER" \
  /TargetDatabaseName:"$SQL_DATABASE" \
  /TargetUser:"$SQL_USER" \
  /TargetPassword:"$SQL_PASSWORD" \
  /TargetTrustServerCertificate:True \
  /p:BlockOnPossibleDataLoss=True \
  /p:DropObjectsNotInSource=False
