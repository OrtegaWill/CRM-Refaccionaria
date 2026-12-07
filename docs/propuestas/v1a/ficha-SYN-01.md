# IT-nnn (SYN-01) — Central simulado y enlace de la sucursal (borrador)

- Estado: **Borrador.** Se lanza con D-01, T-a, T-b, T-e, T-g y T-i decididas (`dudas.md`).
- Programador: uno, carril S (servidor SYN). Modelo: **Opus** (habilitadora grande, seguridad; DEC-177).
- Rama / worktree: `iter/IT-nnn-syn-enlace` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (identidad entre servidores, criptografía, concurrencia, compartidos).
  Integración .NET obligatoria, ≤ 10 min por corrida local. Segunda revisión con Opus (DEC-170, seguridad).

## Entrada
- Especificación: SPEC-SYN-002 §5 (escritura cerrada: solo el estado), §6 (`syn_enlace`, `syn_sucursal_enlace`, `epoca`), §7.1 (alta, desafíos, accesos), §7.2 (contratos), §10 (identidad, TLS, límites, permisos), §14 orden 3.
- Historias: US-SYN-010 (parte: enlace). Requisitos: FR-SYN-007.
- Decisiones: ADR-016 (mismo mecanismo entre servidores), DEC-094/DEC-212 (límites), DEC-138 (sin hospedaje real), DEC-140.
- Datos del negocio: ninguno. Organización, empresa y sucursal de las pruebas son ficticias.

## Objetivo
Un central simulado arranca en modo central; una sucursal se enlaza con un código de un solo uso, guarda su
par de claves y obtiene un token de vida corta por desafío firmado; el enlace se suspende, reactiva, revoca
y cambia de equipo. Los contratos de §7.2 quedan congelados en CORE.

## Alcance
- **Sí:**
  1. `src/backend/Anfitrion.Central/` (T-a): carga los módulos del producto, migra igual que la sucursal, sirve la salud y las rutas `/api/v1/syn/enlace/*`; ninguna ruta de operación con sesión de PC.
  2. `Core.Contratos/Sincronizacion.cs` (nuevo): `SobreDeEvento` (§7.1, con `epoca` y `operacionId`), `IAplicadorDeEvento`, `IConversorDeEvento`, `ISeccionDeVersion`, `IExportadorDeLineaBase`, `IOrdenDelCentral`, con las adiciones de T-e y T-g. Solo firmas.
  3. `syn/0011`: `syn_enlace` (sucursal), `syn_sucursal_enlace` (central; estados `porEnlazar`, `activo`, `suspendido`, `revocado`), código de enlace (solo resumen, un solo uso, vence, modo `adoptar|nueva`), desafío y token del enlace (solo resúmenes), `epoca` en `syn_bandeja_contador` y `syn_bandeja_salida` (1 por omisión). Nombres físicos los fija el programador y los registra en `catalogo-tablas.md` y `modelo-fisico.md`. Privilegios en `TablasDeSincronizacion`.
  4. Permisos `syn.enlace.administrar`, `syn.revision.resolver`, `syn.version.publicar`, `syn.estado.consultar` declarados de una vez, con los roles de D-01, y sus filas en `permisos.md`.
  5. Central: `POST /alta`, `POST /desafios`, `POST /accesos` (§7.1); casos de uso `GenerarCodigoDeEnlace(sucursalId, modo)`, `SuspenderEnlace`, `ReactivarEnlace`, `RevocarEnlace` (sus rutas son del portal, SYN-003); cambio de equipo = código nuevo sobre un enlace activo.
  6. Sucursal: caso de uso `EnlazarSucursal` (genera ECDSA P-256; la privada se guarda como los secretos del instalador, SPEC-INS-001 §6) y comando del servidor `enlazar-central` (URL y código). Cliente HTTP del enlace solo HTTPS y sin opción para ignorar el certificado; las pruebas inyectan el manejador en proceso.
  7. Arnés `Pruebas/Integracion/Sincronizacion/Central/EscenarioCentral.cs`: un central y N sucursales en proceso, cada uno con su base desechable; red simulada (cortar, perder la respuesta, retrasar) y `IReloj` controlado.
  8. `Modulos/Sincronizacion/LEEME.md` y filas de `/syn/enlace` en `catalogo-api.md`.
- **No:** latido, envío, recepción y aplicación (SYN-02, 03); línea base; versiones; rutas del portal; `--unirse` del instalador (V1A-I1); licencias; pantallas; implementaciones de los contratos de §7.2 en otros módulos.

## Reglas y criterios que aplica
BR-CORE-001/002 (ids de la sesión del enlace, nunca del cuerpo), BR-CORE-003 (bitácora), SPEC-SYN-002 §10, ADR-016, NFR-PRO-04 (privilegios).

## Archivos reservados
Crea: `src/backend/Anfitrion.Central/**`; `src/backend/Modulos/Core/Core.Contratos/Sincronizacion.cs`; `database/migrations/syn/0011_*.sql` (número al integrar); `src/backend/Pruebas/{Integracion,Unitarias}/Sincronizacion/**` nuevos.
Modifica: `src/backend/Modulos/Sincronizacion/**`; `src/backend/Plataforma.sln`; `Pruebas/{Arquitectura,Integracion,Unitarias}/*.csproj`; `Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs`; `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs`; `Pruebas/Arquitectura/Reglas/*` (solo si las reglas no descubren el anfitrión nuevo); documentos: `EXP/02-requirements/permisos.md` (filas syn), `EXP/04-architecture/catalogo-api.md` (filas syn), `EXP/05-data-model/{catalogo-tablas.md, modelo-fisico.md}` (filas syn), esta ficha.
Mecánicos permitidos: contadores y huellas de pruebas (`Cuentas*`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas` [`SegundoPermisoPorRuta`], `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1`, las que cuentan migraciones; confirmar con `git grep`). Cualquier otro archivo: detenerse y avisar. `.github/workflows/backend.yml` no se toca.

Comprobación del coordinador antes de lanzar: nadie tiene reservado `Modulos/Core/Core.Contratos/`, `Plataforma.sln`, los csproj de pruebas ni `ComandosDelServidor.cs`.

## Criterios comprobables (pasa o falla; literales propios, L4)
1. El central arranca sobre una base vacía, aplica las mismas migraciones que la sucursal (mismo número) y responde la salud; `POST /api/v1/syn/dispositivos` responde 404 en el central.
2. Arquitectura: `Anfitrion.Central` no referencia `Anfitrion.Sucursal`; ningún módulo referencia un anfitrión; `Core.Contratos/Sincronizacion.cs` no referencia módulos; los miembros de las cinco interfaces son, uno por uno, los literales escritos en la prueba.
3. Alta feliz con código `adoptar` de la sucursal ficticia S → 201 `{ enlaceId, organizacionId, empresaId, sucursalId, modo: "adoptar", epoca: 1 }`; en el central el enlace queda `activo` con la clave pública; en la sucursal, `syn_enlace` con la huella de su clave.
4. Código usado, vencido (reloj + 16 min), inexistente o mal formado, o clave que no es P-256 → 422 `syn.enlace.alta_no_valida` con cuerpos idénticos salvo la correlación.
5. Sexto intento fallido desde el mismo origen en 15 min, ahora con el código correcto → 422 uniforme; a los 15 min de espera, 201 (T-b).
6. Carrera con barrera: dos altas simultáneas con el mismo código → exactamente una 201 y una 422; una sola fila de enlace.
7. Desafío: 32 bytes en base64url, un solo uso. Firma válida → token; desafío repetido, firma de otra clave o desafío vencido → rechazo. Ni el token ni el código aparecen en claro en ninguna columna de ninguna tabla del central (búsqueda del literal).
8. Con el enlace suspendido, `POST /accesos` → 403 `syn.enlace.suspendido`; revocado → 403 `syn.enlace.revocado`; reactivar un suspendido devuelve el acceso; reactivar un revocado → 409; cada cambio con renglón de bitácora y quién.
9. Cambio de equipo: código nuevo y alta con otra clave → la clave anterior ya no obtiene token; la nueva sí.
10. Los ids de organización, empresa y sucursal del token salen del enlace: un acceso con el `enlaceId` de A firmado con la clave de B se rechaza.
11. El cliente del enlace rechaza una URL `http://` antes de llamar y no tiene `ServerCertificateCustomValidationCallback` ni parámetro para ignorar certificados (prueba sobre el código).
12. `enlazar-central` contra el central simulado deja el enlace; repetirlo con el enlace activo se rechaza sin cambiar nada.
13. `ModulosDeNegocioPruebas` y `RolesDeOrigenPruebas` en verde con los cuatro permisos nuevos iguales a `permisos.md`.
14. `dotnet build`, `dotnet format --verify-no-changes`, arquitectura e integración filtrada a `Integracion.Sincronizacion.` en verde, cada corrida ≤ 10 min.

## Advertencias (obligatorias)
- **Contadores, huellas, rutas, series y permisos:** todo permiso, ruta, tabla, migración, serie o evento nuevo se refleja en las pruebas que los cuentan (`Cuentas*` y `CuentasPorModuloPruebas`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas` [`SegundoPermisoPorRuta`], `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1`, las que cuentan migraciones) y en la CI (el grupo «sincronizacion» ya filtra `Integracion.Sincronizacion.`; no se toca). Reconciliar con `main` antes de entregar.
- **Carreras deterministas con barrera** (lección IT-398): `TaskCompletionSource`, `Barrier` o un candado sostenido; nunca `Task.Delay` ni repetir hasta que salga; se afirma el resultado exacto.
- MySQL compartido: una base de central por clase de prueba, borrada al terminar; `SET SESSION`, nunca `SET GLOBAL`.

## Mutaciones que deben morir (DEC-110: seguridad y contratos)
Aceptar un código ya usado; no verificar la firma del desafío; desafío reutilizable; guardar el token en claro; dar acceso con el enlace suspendido; tomar la sucursal del cuerpo y no del enlace; aceptar cualquier certificado.

## Riesgos
Toca la solución, los csproj de pruebas y `Core.Contratos`: compartidos por naturaleza. Si una prueba que lee un documento pide más de lo reservado, se detiene y avisa (L47).

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
