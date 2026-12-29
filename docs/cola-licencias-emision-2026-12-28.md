# Cola «Emisión de licencias desde el portal central» (2026-12-28)

Decisión de Ortega (DEC-336 c): la emisión de licencias entra en la **fase 3** (segunda entrega, DEC-319), después de IT-858 a IT-860; **no bloquea el instalador de la fase 1**. DEC-336 (b): teléfonos y tabletas cuentan dentro del derecho `pcs`, sin derecho aparte. Verificación de solo lectura sobre `main` `13c28a2bd`. Fichas IT-1140 a IT-1149.

## Lo que existe y lo que falta

**Existe (sucursal, L1 a L3: IT-585, 599, 627, 630, 685):**
- verificación sin internet con cadena raíz → emisión → documento y lista de anuladas (`Core.Dominio/Licencias/VerificadorDeLicencia.cs:44-45, 88-160`); raíces públicas por configuración (`OpcionesDeLicencia.cs:15`);
- derechos efectivos, reloj y gracia como dato (`DerechosEfectivos.cs`, `TiempoDeLicencia.cs`);
- `core_licencia` y `core_licencia_tiempo` (`database/migrations/core/0025_licencia.sql`);
- `GET/POST /core/licencia` y `/comprobar` (`Core.Api/RutasDeLicencia.cs:22-31`), comando `instalar-licencia` (`Anfitrion.Sucursal/Program.cs:11-13`), copia en disco y topes en las altas (`TopesDeLicencia.cs`, `ILicencias`);
- pantalla «Licencia» y franja en la aplicación de la sucursal (`app/administracion/licencia/*`);
- en el portal: sesión con segundo factor, confirmación reciente (`Core.Contratos/Portal.cs:58`) y la marca `EsOperador` (`Portal.cs:11`).

**No existe (comprobado con `git grep`):**
- firmador o emisor fuera de pruebas: el único es `Pruebas/Unitarias/Core/LicenciaEmisorDePrueba.cs`;
- llave de emisión en el central, ni su configuración (`docs/propuestas/instalador-del-central.md:16`);
- `core_licencia_emision` ni ninguna tabla de plantillas (§5.4 no la define: hace falta un SC);
- rutas `/portal/licencias*` y `/portal/organizaciones` (`RutasDelPortal.cs:99-101`);
- el permiso `core.plataforma.administrar`: no está en el código ni en `permisos.md`;
- comando `emitir-licencia` (SPEC §8) y procedimiento de la ceremonia de llaves;
- pantalla de emisión en la web del portal (`bibliotecas/portal/portal.rutas.ts`);
- entrega por latido: `RespuestaDeLatido.Licencia` existe pero siempre va `null` (`RecepcionDelCentral.cs:126, 413`), e `InstalarLicencia` fija `recibida_por = 'archivo'` (`InstalarLicencia.cs:120`).

## Tabla

| Ficha | Qué | Frente | Orden | Depende de | Estimación |
|---|---|---|---|---|---|
| IT-1140 | Ceremonia de llaves (documento, sin llaves reales) | win-claude | 1 | — (solo documento; puerta DEC-336 c) | S |
| IT-1141 | Documento y firmador en el dominio | VPS | 2 | — (archivos nuevos; puerta DEC-336 c) | M |
| IT-1142 | Herramienta fuera de línea `licencias …` | win-claude | 3 | IT-1141 | M |
| IT-1143 | Tablas `core_licencia_emision` y `core_licencia_plantilla` y almacén | VPS | 4 | puerta; PR 778; SC de plantillas | M |
| IT-1144 | Llave de emisión por configuración segura | lab-refax | 5 | IT-1141 | S-M |
| IT-1145 | Emitir, renovar, sustituir y revocar (casos de uso) | VPS (Opus) | 6 | IT-1141, 1143 y 1144 | L |
| IT-1146 | Rutas `/portal/licencias` y organizaciones del operador | VPS | 7 | IT-1145; PR 778 y 809; D-1146 | M |
| IT-1147 | Plantillas (caso de uso y rutas) | lab-refax | 8 | IT-1143 y 1146 | M |
| IT-1148 | Pantalla «Licencias» del portal y recorrido | VPS (pantallas) | 9 | IT-1146 y 1147; PR 763 | M-L |
| IT-1149 | Entrega por latido (`recibida_por = sincronizacion`) | VPS (Opus) | 10 | IT-1145; IT-858 a 860 cerradas | M |

Paralelismo posible: {1140, 1141} → {1142, 1143, 1144} → 1145 → {1146, 1149} → 1147 → 1148. Todas son complejas de seguridad: mutaciones (DEC-110) y segunda revisión Opus (DEC-170). Ninguna para duet (orden de Ortega) ni OpenCode.

## Cómo encaja en la fase 3
- Va **después** de IT-858, IT-859 e IT-860. IT-1140 e IT-1141 no tocan código existente: el coordinador puede adelantarlas si Ortega lo permite.
- No toca el instalador de la fase 1. El lugar de la llave en el instalador del central queda para SPEC-INS-002 (DEC-334). Aquí solo se documentan las claves de configuración.
- Al cerrar la cola: una sola demo con el aprobador. El operador emite con plantilla, la sucursal la recibe por latido y por archivo, se revoca y la sucursal sigue vendiendo.

## Decisiones y datos pendientes (no se inventan)
- **N3** `graciaDias`: el campo es obligatorio y nace vacío en la herramienta, la API y la pantalla; no hay valor por omisión.
- **N4** portal en solo consulta para un cliente con licencia vencida: **no se implementa** en esta cola; queda pendiente.
- **N7** quién custodia la raíz y la segunda copia: hueco marcado en IT-1140.
- **N5, N6, N8**, precios y topes de PCs por cliente: los pone el operador al emitir. Ninguna plantilla, cifra de precio ni de PCs entra en el repositorio.
- **SC** (coordinador): tabla `core_licencia_plantilla`, que §8 usa y §5.4 no define.
- **D-1146** (coordinador): `core.plataforma.administrar` = sesión de portal con `EsOperador` y segundo factor; falta su fila en `permisos.md`.
- Organización del proveedor (duda abierta del LEEME de CORE): ¿se lista en `/organizaciones`?
- Conciliación previa: el encabezado de SPEC-SYN-004 dice «Aprobada (DEC-140)» y su §15 dice «Pendiente» (ya anotado en `cola-de-trabajo.md` l. 139).
