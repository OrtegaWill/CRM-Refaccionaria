# IT-272 — Revisión (commit a19d4929)

**Veredicto: PASA.**

- Fidelidad: SPEC-INV-001 R26-1, R26-2 y la línea 331 (el error solo existe al compensar una entrada), con BR-INV-004. La excepción exige `original.Sentido > 0` y ese código exacto (`PropiedadDelLibroPruebas.cs:107-112`); lo demás sigue llegando a la lista esperada, y se conservan las comprobaciones de saldos y costos. No se debilita; el rechazo en sí lo cubre `CompensacionConReservasPruebas.cs:45,79`.
- Reserva: el cambio contra `main` toca solo `PropiedadDelLibroPruebas.cs` y la ficha. Sin cambio de producto.
- No verificado aquí (por encargo): compilación, pruebas y mutación; queda la CI. La mutación la reporta el programador.
