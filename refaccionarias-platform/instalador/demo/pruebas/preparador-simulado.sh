#!/usr/bin/env bash
# Preparador SIMULADO solo para las pruebas del instalador DEMO (IT-445): imita el contrato de SPEC-DEMO-001 §6.4 (tabla por la salida estándar, una vez,
# nada a disco) para probar que la variante DEMO no deja contraseñas en ningún lado. El preparador real es de la fase B. No es un secreto: se genera al azar.
set -euo pipefail
[ "${1:-}" = preparar ] && [ "${2:-}" = --manifiesto ] && [ -f "${3:-}" ] || { echo "Uso: preparar --manifiesto <archivo>" >&2; exit 2; }
echo "usuario · rol · contraseña temporal · vence"
echo "demo.admin · Administrador de empresa · SIM-$(openssl rand -hex 8) · 2099-01-01T00:00:00Z"
