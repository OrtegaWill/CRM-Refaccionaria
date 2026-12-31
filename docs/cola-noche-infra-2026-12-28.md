# Cola nocturna de instalador, infraestructura, CI y documentación (2026-12-27 → 2026-12-28)

Planificador, 2026-12-27. Diez fichas nuevas, IT-1130 a IT-1139, para `win-claude` (PC Windows, Docker local por DEC-331) y `lab-refax` (Linux, valida en local por DEC-325; central en modo pruebas por DEC-334). Todas de especificaciones aprobadas (SPEC-INS-001, SPEC-INS-002) o herramientas de operación; disjuntas entre sí y con los PR abiertos.

**Comprobado hoy** (`gh pr list --state open --json number,files`, ramas `iter/IT-1078-puertas-grep` e `iter/IT-1082-imagen-mysql`, `docs/estado.md`): ninguna reserva de esta tanda coincide con PR 786 (IT-931), 789 (IT-932), 856 (IT-1048: `huella.sh`, `empaquetar.sh`, `instalador/LEEME.md`, `probar-clave-versiones-windows.ps1`), 777 (IT-912), 824 (`pruebas.yml`), IT-1078 (`puertas-instalador.sh` y su prueba) ni IT-1082 (`backend.yml`, `descargar-imagen.sh`). `instalador.yml`, `recorridos.yml` y `volumen.yml`: ningún PR abierto los toca (el 869 ya está fusionado).

Excluido a propósito: respaldo local (DEC-309), fiscal productivo (DEC-295), IT-859, IT-860, OpenCode, `.claude/settings.json`, IT-1041 a IT-1089.

| Orden | Ficha | Frente | Tipo (DEC-104) | Carga estimada | Dependencias |
|---|---|---|---|---|---|
| W1 | IT-1133 cotejo de mensajes de error y códigos de salida del instalador de Windows (acta) | win-claude | revisión sin código | 2 h | ninguna |
| W2 | IT-1132 cortafuegos de Windows: solo el puerto elegido y se quita al desinstalar (prueba; M1 a M3) | win-claude | compleja (revisor Sonnet) | 3 h + CI de Windows | ninguna; si el caso 5 falla, se detiene por defecto |
| W3 | IT-1130 guía del operador para instalar la sucursal en Windows | win-claude | simple (documento) | 2 h | ninguna |
| W4 | IT-1131 guía de solución de problemas de la sucursal en Windows | win-claude | simple (documento) | 2 h | mejor tras IT-1133 (no obligatorio) |
| W5 | IT-1134 CI: imagen de MySQL con reintentos en `instalador.yml`, `recorridos.yml` y `volumen.yml` | win-claude | simple (coordinador fusiona con CI verde) | 1 h | **IT-1082 fusionada** |
| L1 | IT-1138 humo del central después de instalar (CA-1, CA-3; M1 a M4) | lab-refax | compleja (revisor Sonnet) | 3 h | ninguna |
| L2 | IT-1137 cotejo de CA-1 a CA-12 de SPEC-INS-002 contra las pruebas del central (acta) | lab-refax | revisión sin código | 2 h | ninguna |
| L3 | IT-1136 guion para Ortega: el central en modo pruebas en lab-refax | lab-refax | simple (documento) | 2 h | ninguna (remite a IT-1138 como pendiente) |
| L4 | IT-1139 herramienta para leer las fallas de una corrida de la CI | lab-refax | simple (herramienta) | 2 h | ninguna |
| L5 | IT-1135 borrador de enmienda de SPEC-INS-002 (solo redacción; la aprueba Ortega) | lab-refax | simple (documento) | 2 h | ninguna para redactar; PR tras confirmar que la fase 1 está generada (DEC-334, 27) |

Reservas (todas nuevas salvo las marcadas):
- IT-1130 `docs/guias/instalar-sucursal-windows.md`
- IT-1131 `docs/guias/solucion-de-problemas-sucursal-windows.md`
- IT-1132 `refaccionarias-platform/instalador/pruebas/probar-windows.ps1` (existente; solo agregar)
- IT-1133 `docs/aceptacion/COTEJO-mensajes-instalador-windows-2026-12-28.md`
- IT-1134 `.github/workflows/instalador.yml`, `recorridos.yml`, `volumen.yml` (existentes; un paso cada uno)
- IT-1135 `docs/propuestas/enmienda-spec-ins-002-central-en-pc-2026-12-28.md`
- IT-1136 `docs/guias/central-modo-pruebas.md`
- IT-1137 `docs/aceptacion/COTEJO-CA-spec-ins-002-2026-12-28.md`
- IT-1138 `refaccionarias-platform/instalador/pruebas/humo-central.sh`, `probar-humo-central.sh`
- IT-1139 `docs/herramientas/resumen-fallas-ci.sh`, `docs/herramientas/pruebas/probar-resumen-fallas-ci.sh`
Cada ficha incluye además su propio archivo. El coordinador las registra en `docs/estado.md` al lanzar cada una.

**Preguntas para Ortega (no bloquean la cola):**
1. Diagnóstico para soporte (guion que junte estado del servicio, MySQL, certificado y registro sin secretos, en Windows y Linux): no está en SPEC-INS-001; ¿se agrega como enmienda? Sin eso no se escribe ficha (regla dura 1).
2. Central en modo pruebas: ¿nombre local con certificado de prueba (recomendado) o el dominio real? ¿`--clave-firma ninguna` (recomendado) o ensayar la ceremonia? (IT-1136).
3. ¿La CI del central deja de probar Ubuntu 22.04 ahora que el central va a Ubuntu 24.04 (DEC-333)? Va como D-d en IT-1135.
4. Probable defecto que IT-1132 comprobará: reinstalar en Windows con otro puerto deja abierto el anterior (`instalar.ps1:672-677`). Si se confirma, la corrección cambia `instalar.ps1` (ficha aparte).
