# Plan de iteraciones: autorización por equipo físico, fases 1 a 3

Base: DEC-314, ADR-018 (borrador `02-ADR-018.md`), enmienda de SPEC-SYN-001 (`03-enmienda-SPEC-SYN-001.md`). La fase 0 la hace Ortega.
Todas las rutas son relativas a `refaccionarias-platform/src/` salvo que digan otra cosa. `B/` = `backend/`, `F/` = `frontend/`.

## 1. Reglas de este plan

1. **Puertas.**
   - **Fase 1:** se programa ya; **nada entra a `main`** hasta que Ortega confirme que la PC pasó la fase 0 (P5 de la comparación propone la rama `integra/autorizacion-fase1`).
   - **Fase 2:** se programa solo con los resultados de iPhone y Android.
   - **Fase 3:** al final. El retiro del método anterior se hace solo con cero equipos en ese método y con la aprobación de Ortega.
2. **Todas son complejas** (DEC-104: seguridad), con revisor Sonnet y **segunda revisión Opus** (DEC-170), salvo IT-853, que es simple. Las pruebas de integración corren en GitHub (DEC-298): `docs/herramientas/probar-en-github.sh '<filtro>'`.
3. **Invariantes que revisa cada revisión:**
   - Ninguna PC del método anterior deja de entrar.
   - Un equipo con huella nunca entra solo por `X-Dispositivo`.
   - La huella sale de `Connection.ClientCertificate`, nunca del cuerpo ni de un encabezado (salvo IT-859).
   - Nada de «Qué se dejó fuera».
   - Ningún certificado ni llave en el repositorio: las pruebas generan certificados efímeros en memoria (`CertificateRequest` + `CreateSelfSigned`, ECDSA P-256 y RSA 2048) y usan Kestrel real en `127.0.0.1:0`, como `B/Pruebas/Integracion/Sincronizacion/Central/TopesDeCuerpoConKestrelPruebas.cs`.
4. **Choques con lo abierto**, verificados con `gh pr diff --name-only` de los 35 PR abiertos y con `docs/estado.md`:
   - `F/aplicacion/src/app/administracion/pcs/*`: PR 648, 676, 689 y 693.
   - `B/Modulos/Sincronizacion/Sincronizacion.Aplicacion/AltaDePcDelPortal.cs` y `Sincronizacion.Dominio/ErroresSincronizacion.cs`: PR 669 (IT-825).
   - `refaccionarias-platform/docs/04-architecture/catalogo-api.md`: PR 663 y 669.
   - `B/Modulos/Sincronizacion/LEEME.md`: PR 684.
   - `B/Modulos/Core/LEEME.md`: PR 661.
   - `diccionario-datos.md`: reserva de IT-826 (PR 690).
   - Ningún PR abierto toca los demás archivos de este plan (`ServidorWeb.cs`, `CanalDePeticionesMiddleware.cs`, `Core.Contratos/Dispositivos.cs`, `CasosDeUsoDeSesion.cs`, `RutasDeSesion.cs`, `CasosDeUsoDeActivacion.cs`, `CasosDeUsoDeDispositivos.cs`, `AltaDePcPorOrden.cs`, `Mapeos.cs`, `migrations/syn/`, `instalador/`, `nucleo/dispositivo/`, `nucleo/sesion/`, `app.ts`).
5. **Archivos compartidos por naturaleza** (CLAUDE.md, regla 6): `Core.Contratos/Dispositivos.cs` es solo de IT-842; `Sincronizacion.Api/SincronizacionModulo.cs` pasa de IT-844 a IT-845 y luego a IT-846, en cadena; `ServidorWeb.cs` es de IT-842 y luego de IT-847.

## 2. Fase 1: servidor y PC (13 fichas, unas 86 h)

| Ficha | Objetivo | Archivos reservados | Depende de | Pruebas y mutaciones | Horas | Quién |
|---|---|---|---|---|---|---|
| **IT-841** | `syn/0028`, guion de reversa y dominio «autorizar de nuevo» | Ficha completa en `05-ficha-primera-iteracion.md` | ADR-018 y enmienda aprobados | CA-314-08 (dominio), esquema y reversa; M-314-4 (dominio) | 6 | VPS |
| **IT-842** | Huella desde TLS: contrato, Kestrel `AllowCertificate`, verificador por huella, canal; `X-Dispositivo` y la posesión rechazan PCs con huella | `B/Modulos/Core/Core.Contratos/Dispositivos.cs` (solo agregar: `HuellaDeConexion`, `IVerificadorDeEquipoPorCertificado`, `ICierreDeSesionesDePc`); `B/Anfitrion.Sucursal/Web/ServidorWeb.cs` (solo `ConfigurarHttps`: modo y validación); `B/Anfitrion.Sucursal/Web/HuellaDeLaConexion.cs` (nuevo); `B/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs`; `B/Modulos/Sincronizacion/Sincronizacion.Infraestructura/VerificadorDeEquipoPorCertificado.cs` (nuevo); `.../Sincronizacion.Infraestructura/Registro.cs` (una línea); `B/Modulos/Sincronizacion/Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs` (solo `IdentificarDispositivo` y `VerificadorDePosesion`); `B/Pruebas/Integracion/Sincronizacion/HuellaEnElCanalPruebas.cs` (nuevo); `B/Pruebas/Integracion/Sincronizacion/MontajeConCertificadoDeCliente.cs` (nuevo, ayudante de Kestrel y certificados efímeros) | IT-841 | CA-314-03, 04, 05, 06 (403 al suspender o revocar), 10, 11; **M-314-1, M-314-2, M-314-3** | 10 | local (programador-1, Opus) |
| **IT-843** | Sesión sin desafío con certificado reconocido | `B/Modulos/Core/Core.Aplicacion/CasosDeUsoDeSesion.cs`; `B/Modulos/Core/Core.Api/RutasDeSesion.cs`; `B/Pruebas/Integracion/Core/SesionConHuellaPruebas.cs` (nuevo) | IT-842 | Inicio y renovación con huella sin `dispositivo`; con `dispositivo` de una PC con huella, se ignora; renovar desde otra huella cierra la sesión; M-314-3 en la ruta de sesión | 5 | VPS |
| **IT-844** | `POST /syn/activacion/equipo` y `GET /syn/equipo` | `B/Modulos/Sincronizacion/Sincronizacion.Aplicacion/ActivacionDeEquipo.cs` (nuevo: caso de uso y consulta del equipo); `B/Modulos/Sincronizacion/Sincronizacion.Api/RutasDeActivacion.cs`; `.../Sincronizacion.Api/SincronizacionModulo.cs` (solo registros); `B/Pruebas/Integracion/Sincronizacion/ActivacionDeEquipoPruebas.cs` (nuevo); `.../ActivacionDeEquipoConcurrentePruebas.cs` (nuevo) | IT-842 (en paralelo con IT-843) | CA-314-01, 02, 03 (sin certificado: 422), 04 (huella en el cuerpo); límites por origen y por código; huella repetida | 8 | VPS u OpenCode |
| **IT-845** | Autorizar de nuevo (código sobre activa o revocada, nombre y licencia), anular código, editar; orden `altaPc` en la sucursal | `B/Modulos/Sincronizacion/Sincronizacion.Aplicacion/CasosDeUsoDeDispositivos.cs` (`GeneradorDeCodigos`, `GenerarCodigo`, editar y anular nuevos); `.../Sincronizacion.Aplicacion/AltaDePcPorOrden.cs`; `.../Sincronizacion.Aplicacion/ActivacionDeEquipo.cs` (pasa de IT-844); `.../Sincronizacion.Api/RutasDeDispositivos.cs`; `.../SincronizacionModulo.cs`; `B/Pruebas/Integracion/Sincronizacion/AutorizarDeNuevoPruebas.cs` (nuevo) | IT-844 | CA-314-08 completo (mismo id y caja; la huella anterior da 403); 409 en suspendida; 422 de nombre repetido; licencia (P4); **M-314-4** | 8 | VPS |
| **IT-846** | Revocar cierra las sesiones (local y por orden `revocarPc`) | `B/Modulos/Core/Core.Aplicacion/CierreDeSesionesDePc.cs` (nuevo, implementa el puerto); `B/Modulos/Core/Core.Api/CoreModulo.cs` (una línea); `.../Sincronizacion.Aplicacion/CasosDeUsoDeDispositivos.cs` (solo `RevocarDispositivo`; pasa de IT-845); `.../Sincronizacion.Aplicacion/CambiosYOrdenesEnLaSucursal.cs` (solo `OrdenSobrePc`, revocar); `B/Pruebas/Integracion/Sincronizacion/RevocarCierraSesionesPruebas.cs` (nuevo) | IT-845 | CA-314-06 (sesión cerrada en `core_sesion`, en la misma transacción; si falla el cierre, no se revoca) | 5 | local (programador-1) |
| **IT-847** | Certificado del servidor sin reinicio: `ServerCertificateSelector`, recarga al cambiar el archivo, vigencia dinámica | `B/Anfitrion.Sucursal/Web/ServidorWeb.cs` (pasa de IT-842); `B/Anfitrion.Sucursal/Web/CertificadoDelServidor.cs` (nuevo: vigila y recarga); `B/Pruebas/Integracion/Core/RenovacionDelCertificadoPruebas.cs` (nuevo) | IT-842 | CA-314-12 (parte del servidor: archivo nuevo servido sin reiniciar y `GET /core/respaldos/estado` con la fecha nueva); CA-314-13 (archivo dañado: sigue el anterior y queda en el registro); `VigenciaDelCertificadoPruebas.cs` sigue en verde | 5 | VPS |
| **IT-848** | Tarea diaria de renovación (Windows: Programador de tareas como SYSTEM; Linux: `systemd` timer como root), 730 días con menos de 60; mensajes finales y LEEME | `refaccionarias-platform/instalador/windows/renovar-certificado.ps1` (nuevo); `instalador/linux/renovar-certificado.sh` (nuevo); `instalador/windows/instalar.ps1` (registrar la tarea y el mensaje de l.1222-1223); `instalador/linux/instalar.sh` (unidad y timer, mensaje de l.1132-1133); `instalador/windows/lib/comun.ps1` y `instalador/linux/lib/comun.sh` (solo si se extrae la emisión a una función común); `instalador/LEEME.md` (sección «Vigencia y renovación…», l.162-181); `instalador/pruebas/probar-windows.ps1`, `instalador/pruebas/probar-linux.sh` (solo agregar) | ninguna (paralela desde el inicio) | CA-314-12 (parte del instalador): con el certificado a 59 días la tarea emite uno nuevo con la misma autoridad; con 61 no hace nada; el servicio no lee la llave de la autoridad (permisos comprobados) | 8 | local o VPS (CI Windows y Linux del instalador) |
| **IT-849** | `autorizar-equipo.ps1` y la guía para autorizar una PC | `refaccionarias-platform/instalador/windows/autorizar-equipo.ps1` (nuevo); `instalador/windows/lib/equipo.ps1` (nuevo: comprobación de cuenta, política `AutoSelectCertificateForUrls` sin borrar entradas, creación con TPM y respaldo en software, borrar el certificado si se rechaza); `instalador/pruebas/probar-autorizar-equipo-windows.ps1` (nuevo); `refaccionarias-platform/docs/guias/autorizar-equipos.md` (nuevo, parte PC) | contrato de `POST /syn/activacion/equipo` (enmienda §5); no necesita IT-844 fusionada | CA-314-07 (cuenta distinta a la del escritorio: se detiene antes de usar el código); código rechazado: el certificado creado se borra; política existente conservada; modo preparar sin crear certificados | 8 | local (la CI de Windows lo corre; en la Mac no se ejecuta) |
| **IT-850** | Aplicación: `GET /syn/equipo` al abrir, sesión sin prueba si el equipo está autorizado, mensajes, borrar la llave de IndexedDB tras autorizar de nuevo | `F/bibliotecas/nucleo/dispositivo/equipo.servicio.ts` (nuevo) y su spec; `F/bibliotecas/nucleo/dispositivo/syn.mensajes.ts` (solo agregar los 8 textos del documento); `.../dispositivo/index.ts`; `.../dispositivo/dispositivo.servicio.ts` (solo borrar la identidad); `F/bibliotecas/nucleo/sesion/sesion.servicio.ts` (no pedir prueba si el equipo está autorizado); `F/aplicacion/src/app/app.ts`; spec nuevos | IT-843 e IT-844 (por contrato; se prueba con dobles) | Las 8 ramas de mensaje; PC del método anterior sin cambios (`sesion.dispositivo.spec.ts` y `dispositivo.servicio.spec.ts` en verde); DEC-090 | 8 | local (programador-2) |
| **IT-851** | Administración > Equipos: protección, método, código vigente con su hora, editar, anular código, autorizar de nuevo, historial | `F/aplicacion/src/app/administracion/pcs/*`; `F/bibliotecas/nucleo/dispositivo/dispositivos.servicio.ts` y `dispositivos.tipos.ts` | IT-845 y **fusión de los PR 648, 676, 689 y 693** | Pruebas de pantalla con filtro; teclado completo; sin la huella completa en pantalla | 8 | local (programador-2) |
| **IT-852** | Central: `altaPc` y «otro código» sobre una PC activa o revocada en el portal | `B/Modulos/Sincronizacion/Sincronizacion.Aplicacion/AltaDePcDelPortal.cs`; `B/Pruebas/Integracion/Sincronizacion/Central/AltaDePcDesdeElPortalPruebas.cs` (solo agregar) | IT-845 y **fusión del PR 669** | La orden llega y se ejecuta; suspendida: `transicion_invalida` | 5 | VPS |
| **IT-853** (simple) | Documentación: filas de `catalogo-api.md`, `diccionario-datos.md` (`syn_dispositivo`), LEEME de Sincronización y Core, `adr/README.md` | Esos archivos | Fusión de los PR 663, 669, 684, 661 y 690 | Ninguna (texto) | 2 | coordinador o Haiku |

**Orden y paralelismo de la fase 1:**

- **Ola A, en paralelo:** IT-841, IT-848, IT-849.
- **Ola B:** IT-842, tras IT-841.
- **Ola C, en paralelo:** IT-843, IT-844, IT-847 y IT-850, que puede empezar con dobles en cuanto esté el contrato.
- **Ola D, en cadena:** IT-845, luego IT-846.
- **Al final:** IT-851 e IT-852, cuando se fusionen los PR que las bloquean, y IT-853.

Ruta crítica: 841 → 842 → 844 → 845 → 846, unas 37 h.

**Terminado (fase 1):**
- CA-314-01 a 08 y 10 a 13 en verde, y las cuatro mutaciones muertas.
- La lista del §3 en verde sin tocar sus aserciones.
- La guía `docs/guias/autorizar-equipos.md` (PC).
- Ortega confirma que la PC pasó la fase 0. **Hasta entonces, nada entra a `main`.**

## 3. Pruebas existentes que deben seguir pasando (activación, posesión y canal)

Sin cambiar sus aserciones (rutas bajo `B/Pruebas/`):

| Grupo | Archivos |
|---|---|
| Activación | `Integracion/Sincronizacion/ActivacionPruebas.cs`, `ActivacionConcurrentePruebas.cs`, `ActivacionSinInternetPruebas.cs`, `LimitesPorOrigenYCodigoPruebas.cs`, `ComandosDelServidorPruebas.cs` (`codigo-primera-pc`), `NombreDePcPruebas.cs` |
| Posesión y canal | `Integracion/Sincronizacion/PosesionYCanalPruebas.cs`, `TipoDePcEnElCanalPruebas.cs`, `ActividadDePcPruebas.cs`, `ArranqueDeProduccionPruebas.cs` (l.46: `BastaParaAbrirSesion` falso); `Integracion/Core/CanalDePeticionesPruebas.cs`, `SegundaBarreraDelCanalPruebas.cs`, `TipoDePcEnElCanalDirectoPruebas.cs`, `DispositivoYConfiguracionDeArranquePruebas.cs`, `RutasDeSesionPruebas.cs`, `SesionPruebas.cs`, `LecturaHistoricaPruebas.cs` |
| Administración de PCs | `Integracion/Sincronizacion/AdministracionDePcPruebas.cs` (incluye DEC-091, l.308), `EsquemaSincronizacionPruebas.cs`; `Unitarias/Sincronizacion/DispositivoPruebas.cs` (l.79: revocada rechaza las transiciones de siempre; sigue en verde porque «autorizar de nuevo» es un método nuevo), `RenombrarDispositivoPruebas.cs` |
| Central y emergencia | `Integracion/Sincronizacion/Central/AltaDePcDesdeElPortalPruebas.cs`, `AltaDePcBordesPruebas.cs`, `ReactivarPcDesdeElPortalPruebas.cs`, `SesionDeEmergenciaPruebas.cs`, `RutasDeSesionDeEmergenciaPruebas.cs`, `EmergenciaPruebas.cs` |
| Certificado | `Integracion/Core/VigenciaDelCertificadoPruebas.cs` |
| Pantallas (`F/`) | `bibliotecas/nucleo/dispositivo/{almacen-identidad,claves,dispositivo.servicio,dispositivos.servicio}.spec.ts`, `bibliotecas/nucleo/sesion/{sesion.dispositivo,sesion.servicio,sesion.verificar}.spec.ts`, `aplicacion/src/app/activar-pc/activar-pc.spec.ts`, `aplicacion/src/app/administracion/pcs/{pcs,codigo-pc}.spec.ts`, `aplicacion/src/app/inicio-sesion/inicio-sesion.spec.ts` |
| Instalador | `refaccionarias-platform/instalador/pruebas/probar-windows.ps1`, `probar-linux.sh`, `probar-autoridad-linux.sh`, `probar-confiar-pc-linux.sh` |

Si alguna se rompe, la ficha se detiene y avisa: romperla es señal de que una PC del método anterior dejaría de entrar.

## 4. Fase 2: teléfonos y tabletas (3 fichas, unas 22 h)

Solo con los resultados de iPhone y Android. Si una plataforma falla en la fase 0, se detiene esa plataforma.

| Ficha | Objetivo | Archivos reservados | Depende de | Pruebas y mutaciones | Horas | Quién |
|---|---|---|---|---|---|---|
| **IT-854** | Tipos `movil` y `tableta`; `POST /syn/activacion/movil` y `GET /syn/activacion/movil/{ficha}` (RSA 2048, `.p12` 3DES, perfil iOS, contraseña ≥12, en memoria y solo 5 min) | `refaccionarias-platform/database/migrations/syn/00NN_tipos_movil_y_tableta.sql` (siguiente libre) y su reversa en `database/reversas/syn/`; `B/Modulos/Sincronizacion/Sincronizacion.Aplicacion/ActivacionDeMovil.cs` (nuevo); `.../Sincronizacion.Infraestructura/EntregaUnicaEnMemoria.cs` (nuevo); `.../Sincronizacion.Api/RutasDeActivacion.cs`; `.../SincronizacionModulo.cs`; `B/Pruebas/Integracion/Sincronizacion/ActivacionDeMovilPruebas.cs` (nuevo) | Fase 1 integrada | CA-314-09 (la segunda descarga falla; después de 5 min, 404); el archivo no toca disco ni base ni registro (se comprueba con un registro de prueba y con la tabla); la huella del `.p12` entregado entra por TLS; tipo `movil` con `*` pasa el paso 6 del canal | 12 | VPS (Opus) |
| **IT-855** | Pantalla `/autorizar-equipo` (teléfonos; en una PC explica el guion; «iPhone en otro navegador») | `F/aplicacion/src/app/autorizar-equipo/*` (nuevo); `F/aplicacion/src/app/app.routes.ts` (una ruta); `F/bibliotecas/nucleo/dispositivo/syn.mensajes.ts` (solo agregar) | IT-854 (contrato) | Pruebas de pantalla; la contraseña se muestra una vez y no se guarda | 6 | local (programador-2) |
| **IT-856** | Guía de iPhone y Android con imágenes | `refaccionarias-platform/docs/guias/autorizar-equipos.md` (secciones de móviles) e imágenes en `docs/guias/imagenes/` | IT-855 | Revisión de texto. Las capturas las toma Ortega en su prueba o salen del propio sistema: no se inventan | 4 | coordinador |

## 5. Fase 3: cambio de sucursal, emergencia y retiro (4 fichas, unas 39 h)

| Ficha | Objetivo | Archivos reservados (principales) | Depende de | Pruebas y mutaciones | Horas | Quién |
|---|---|---|---|---|---|---|
| **IT-857** | La huella viaja al central en `syn.pc.actualizada`, como campo opcional de la v1 (si P3 = A; con B, esto pasa a la fase 1) | `.../Sincronizacion.Aplicacion/PcsEnElCentral.cs`, `ReenvioDePcs.cs`, `LineaBaseDePcs.cs`; pruebas de `Integracion/Sincronizacion/Central/` (nuevas) | Fase 1 | Evento viejo sin huella sigue aplicándose; huella repetida en el central va a revisión | 5 | VPS |
| **IT-858** | Reasignar de sucursal con la misma huella | Orden nueva del central (`CambiosYOrdenesEnElCentral.cs`, `CambiosYOrdenesEnLaSucursal.cs`), puerto de turno abierto de POS en `Core.Contratos` (POS lo implementa; SYN no lee POS), pruebas nuevas | IT-857 | Suspendido, sin turno y al corriente: se mueve; si falta una condición, se rechaza; el destino lo da de alta solo cuando el origen confirma | 12 | VPS (Opus) |
| **IT-859** | Emergencia por huella: Caddy pide el certificado (`client_auth` en modo `request`), **sobrescribe siempre** el encabezado y el central lo acepta solo de su proxy de confianza; enmiendas de ADR-015 punto 6 y SPEC-SYN-005 §7 | `refaccionarias-platform/instalador/central/plantillas/Caddyfile`, `.../Sincronizacion.Aplicacion/IdentidadDeEmergencia.cs`, anfitrión central, aplicación (sesión de emergencia), pruebas nuevas | IT-857 | Encabezado de huella enviado por el cliente a Caddy: se reemplaza; encabezado sin pasar por el proxy: se ignora; PC con huella abre sesión de emergencia | 12 | VPS (Opus) |
| **IT-860** | Retiro del método anterior: `POST /syn/activacion` (JWK), `/syn/desafios`, posesión, `X-Dispositivo` e IndexedDB (`F/bibliotecas/nucleo/dispositivo/{claves,almacen-identidad}.ts`) | Los de esas piezas; sin migración que borre `clave_publica` | **Cero equipos con método `navegador` (lista de IT-851) y aprobación escrita de Ortega** | La lista del §3 se reemplaza por sus equivalentes con huella; conteo de equipos del método anterior = 0 antes de empezar | 10 | local (programador-1) |

## 6. Resumen

| Fase | Fichas | Horas | Puerta |
|---|---|---|---|
| 1 | 13 (IT-841 a IT-853) | ~86 | No entra a `main` hasta que Ortega confirme la PC |
| 2 | 3 (IT-854 a IT-856) | ~22 | Resultados de iPhone y Android |
| 3 | 4 (IT-857 a IT-860) | ~39 | IT-860: cero equipos del método anterior y aprobación de Ortega |
| Total | 20 | ~147 | — |

Los números IT-842 en adelante son provisionales: el coordinador los confirma al escribir cada ficha, porque la cola puede usar otros antes.

**Adición DEC-316 (Mac como puesto de trabajo):** IT-861 (fase 3b, ~20-30 h, provisional): `autorizar-equipo.sh` con llavero de macOS (Secure Enclave si la fase 0 lo permite), confianza con `security add-trusted-cert`, preferencia de identidad del llavero para Safari y política de Chrome según resultados, valores `llavero` y `enclave` de `proteccion` en migración propia, y guía para la Mac. Depende de que la PC con Windows pase la fase 0 y de las pruebas de la Mac de la fase 0. No cambia IT-841 a IT-853.

**Adición de la segunda revisión Opus de IT-841 (2026-12-24, coordinador):**
1. **IT-857 pasa a la fase 1 y va ANTES de IT-844.** Con P3 = A (se conserva la clave pública) una PC nueva que se activa solo con huella llegaría al central activa con clave y huella NULL y violaría `ck_syn_dispositivo_clave` (`PcsEnElCentral.cs:14,83,96`): la huella debe viajar en `syn.pc.actualizada` (campo opcional de la v1; la huella no es secreta, DEC-276 no se rompe) desde la fase 1. La enmienda §7 línea 88 se corrige en ese sentido. IT-844 depende de IT-857.
2. **IT-842 debe rechazar con huella en `ProbarPosesion` y `EmitirDesafio` a toda PC con `UsaHuella`** (aunque conserve `clave_publica`): una revocada que se autoriza de nuevo no puede revivir su llave del navegador. Además: huella solo del certificado TLS; `proteccion` por `DeNombre` con 422 si es inválida; violaciones de `uq_syn_dispositivo_huella_vigente` y `nombre_vigente` como 422 uniforme (intento fallido), nunca 500.
3. **IT-845:** no abrir la reautorización de revocadas sin pedir lugar en la licencia (P4); revocar cierra sesiones en la misma transacción (IT-846).
4. **IT-841b (pequeña, VPS, después de fusionar el PR 696):** la guarda de la reversa niega también las PCs activas o suspendidas con huella y con clave; reversa idempotente (respaldo con llave primaria o `INSERT … IGNORE`); `AutorizarConHuella` valida el enum de `proteccion` y no admite `Archivo` en una PC; autorizar de nuevo una activa con la misma huella no cambia `ActivadaEn` ni sube la versión (comparación de arreglos por contenido en `InterceptorDeBitacora`, si cabe en la reserva; si no, se avisa).
