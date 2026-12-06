# Iteraciones propuestas — Ola V1-a: sincronización sucursal-central (BORRADOR)

Plan técnico propuesto por un agente de planeación (DEC-240). No lanza nada: lo aprueba el coordinador
(DEC-032) y asigna los IT-nnn. Rutas relativas a `refaccionarias-platform/`. Nombres provisionales SYN-nn
(carril de servidor SYN) y V1A-xx (otros carriles).

## Entrada

- SPEC-SYN-002 (Aprobada, DEC-140; con E-1 y E-2 de SC-033, DEC-239/240), SPEC-SYN-003 y SPEC-SYN-004
  (Aprobadas, DEC-140). DEC-138 (central en un servidor virtual; **no se contrata**: en esta ola el central
  solo existe **simulado, en proceso, en las pruebas y en la CI**). DEC-142 punto 3 (no habrá otra
  sucursal antes del portal: responde N1).
- Construido hoy (`main` en `0fbb7774`): `Modulos/Sincronizacion` con dispositivos, activación,
  desafíos de PC y bandeja de salida; `syn/0001` a `syn/0010`. Ya están **todas** las correcciones de
  SPEC-SYN-002 §13.1 (eventos al final, purga solo de enviados, `operacion_id`, reintento ante 1213/1205;
  ver `Modulos/Sincronizacion/LEEME.md`) y los eventos de §13.2/§13.3 están declarados en VEN, POS, FIN,
  COM, CORE y TER. Faltan los de traspasos entre sucursales (`inv.solicitud_red.*`,
  `inv.existencia.publicada`), que son de V1-d.
- **No existe:** `Anfitrion.Central` (`arquitectura-modular.md` §8, «previsto»), ningún contrato de
  §7.2 en `Core.Contratos`, ninguna tabla del central ni del enlace, los permisos `syn.enlace.*`,
  `syn.revision.resolver`, `syn.version.publicar`, `syn.estado.consultar` (no están en `permisos.md`).

## Carriles y orden

```
S  servidor SYN (serie):  SYN-01 ─► SYN-02 ─► SYN-03 ─► SYN-04 ─► SYN-05 ─► SYN-06 ─► SYN-07 ─► SYN-08 ─► SYN-09
M  aplicadores/exportadores, cada uno en el carril de SU módulo (tras SYN-03 / SYN-04):
                          V1A-INV, V1A-VEN, V1A-POS  (después V1A-FIN, V1A-COM, V1A-TER, V1A-FIS, V1A-TAL)
K  CORE (serie, Modulos/Core): V1A-K1 exportador y versión de CORE ─► V1A-K2 escritura cerrada ─► L1..L3 licencias (SYN-004 pasos 1-5)
C  catálogo de versión:   V1A-CAT, V1A-AUT, V1A-VEND (descuentos)  (tras SYN-05)
I  instalador (serie):    V1A-I1 --unirse y época al restaurar ─► V1A-I2 paquete del central para Linux
P  portal (SYN-003):      V1A-P1..P4 servidor (tras SYN-02) · pantallas del portal (tras P1)
```

- Un solo programador por módulo a la vez (regla de exclusividad). El carril S tiene toda la carpeta
  `Modulos/Sincronizacion`, `database/migrations/syn/` y `Pruebas/*/Sincronizacion/**`: sus iteraciones
  van en serie y se encadenan sobre ramas revisadas (memoria «Programadores en paralelo»).
- Los carriles M, C y K **no tocan SYN**: implementan los contratos de §7.2 (que SYN-01 congela en
  `Core.Contratos`) dentro de su propio módulo, cuando ese módulo esté libre (hoy COM y FIN están en V1-b;
  VEN y POS en E2). Se prueban con el arnés `EscenarioCentral` que deja SYN-01.
- `Anfitrion.Central/**` lo crea SYN-01 y es del carril S hasta SYN-04; el portal (P) lo toma después,
  por subcarpeta (`Anfitrion.Central/Portal/**`), y `Program.cs` del central tiene un solo dueño a la vez.
- Paralelismo útil: S + K + I + uno de M a la vez desde que SYN-01 esté en `main`.

## Iteraciones

Todas son **complejas** (DEC-104: sincronización, concurrencia, seguridad, dinero e inventario en
tránsito): integración .NET obligatoria, ≤ 10 min por corrida local, revisor y aprobador al cierre.
Segunda revisión con Opus (DEC-170) donde se marca «2R».

| Id | Qué hace | Spec / historias / CP | Archivos reservados (crea o modifica) | Depende | Modelo | Mutaciones que deben morir |
|---|---|---|---|---|---|---|
| **SYN-01** | Habilitadora del central y enlace: `Anfitrion.Central`; contratos §7.2 en CORE (con T-e/T-g); `syn/0011` (enlace, código, desafío y token del enlace, `epoca`); permisos `syn.*` nuevos; `POST /alta`, `/desafios`, `/accesos`; suspender, reactivar, revocar, cambio de equipo; comando `enlazar-central`; arnés `EscenarioCentral` | SYN-002 §5, §6, §7.1-7.2, §10; FR-SYN-007; US-SYN-010 | `Anfitrion.Central/**` (nuevo); `Core.Contratos/Sincronizacion.cs` (nuevo); `Modulos/Sincronizacion/**`; `syn/0011_*`; `Pruebas/*/Sincronizacion/**`; `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs`; `Plataforma.sln`; csproj de pruebas; `Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs`; `permisos.md` (filas syn); `catalogo-api.md` (filas syn); `catalogo-tablas.md`, `modelo-fisico.md` (filas syn) | D-01, T-a, T-e, T-g | **Opus**, 2R | código reusado; firma no verificada; token en claro; acceso con enlace suspendido; certificado inválido aceptado |
| **SYN-02** | Latido y monitoreo mínimo; tarea de envío (lote, tope, sin partir operación, espera creciente con azar); `POST /eventos` con todos los errores de §7.1; recepción idempotente; purga con `purgable_hasta`; `syn/0012` (`syn_bandeja_entrada`, `syn_estado_sucursal`) | §7.1, §8.1, §8.2, §9.3 (reloj, disco); FR-SYN-008; US-SYN-011; CP-SYN-61, 62, 73; PS-55 | `Modulos/Sincronizacion/**`; `Anfitrion.Central/**`; `syn/0012_*`; `Pruebas/*/Sincronizacion/**` | SYN-01; T-c, T-d | Sonnet, 2R | confirmar antes de guardar; saltar hueco; purgar sin estado; lote con evento ajeno; partir operación |
| **SYN-03** | Aplicación en el central: una tarea por sucursal, operación en una transacción, conversores, `enEspera`/`enRevision`, bloqueo solo de lo mismo, empresa de las referencias, sin eco; cola de revisión (casos de uso); `syn/0013` (`syn_revision`) | §8.3, §8.4, §9.2; FR-SYN-009; CP-SYN-63, 64, 65 | ídem SYN-02 con `syn/0013_*` | SYN-02 | **Opus**, 2R | sin agrupar por operación; sin comparar empresa; detener todo por una; eco; descartar dinero |
| **SYN-04** | Línea base «adoptar» (lectura consistente, corte, partes reanudables con resumen, totales por módulo, repetir o abandonar) y conciliación diaria; `syn/0014` (línea base, `syn_conciliacion`) | §8.6 pasos 1-5, §8.10; FR-SYN-010; US-SYN-012; CP-SYN-71 | ídem con `syn/0014_*` | SYN-03; **T-h (ADR)** | Sonnet, 2R | corte fuera de la lectura; parte con resumen distinto; activar con totales distintos; conciliar ignorando pendientes |
| **SYN-05** | Versiones completas: publicar (central), firma, índice y partes reanudables, validar en tablas de paso, activar en una transacción, `rechazada` y sigue la anterior; paso de propiedad (§8.6 paso 6); `syn/0015` (`syn_version_publicada`, `syn_version_recibida`) | §8.5, §8.6.6; BR-CORE-009; CP-SYN-66, 67, 89, 90 | ídem con `syn/0015_*` | SYN-04; V1A-K1 (sección CORE) | Opus, 2R | activar por partes; firma no verificada; número que baja |
| **SYN-06** | Flujo de cambios hacia la sucursal (`syn_cambio`, `GET /cambios`, cursor) y órdenes del central (`syn_orden`, lista cerrada, `POST /ordenes/{id}/resultado`, bitácora en la sucursal) | §8.8 (con E-1), §10 órdenes; CP-SYN-87 | ídem con `syn/0016_*` | SYN-05 | Sonnet, 2R | orden fuera de la lista; cursor que salta |
| **SYN-07** | Sucursal nueva (modo `nueva`): sin `primera-configuracion`; descarga versiones activas y terceros con reanudación | §8.7; FR-SYN-011 | ídem | SYN-06; V1A-I1 | Sonnet | instalar con datos de negocio propios |
| **SYN-08** | Restauración: época en la sucursal y en el central, recuperación de lo perdido con los mismos aplicadores, salto de folios autorizado sin internet (DEC-140) | §8.9, §9.3 servidor copiado; CP-SYN-68, 69, 70 | ídem; `Core` solo si el salto de folios lo exige (avisar) | SYN-07; V1A-I1 | **Opus**, 2R | aceptar época vieja; repetir folio |
| **SYN-09** | Prueba de 72 h simuladas con reloj controlado y cortes al azar; carga; ejemplo literal de cada versión de cada evento | §11; NFR-SIN-01/02; CP-SYN-60, 72 | `Pruebas/Integracion/Sincronizacion/**`; `Pruebas/Rendimiento/**` (si aplica) | SYN-08; M de VEN, POS, INV | Sonnet | totales que se comparan contra sí mismos |
| V1A-INV | `IAplicadorDeEvento` e `IExportadorDeLineaBase` de INV; secuencia de movimiento que asigna el central (§6, tabla de efectos); conversores y ejemplos literales | §7.2, §6 | `Modulos/Inventarios/**`; `Pruebas/Integracion/Inventarios/Sincronizacion*` | SYN-03 (aplicar) y SYN-04 (exportar) | Sonnet, 2R | aplicar dos veces cambia saldo |
| V1A-VEN / V1A-POS | Lo mismo para `ven.*` y `pos.*` | §7.2, §7.3 | `Modulos/Ventas/**` · `Modulos/Caja/**`; sus pruebas `Sincronizacion*` | ídem; carril VEN/POS libre | Sonnet, 2R | ídem; venta sin pago visible |
| V1A-FIN, COM, TER, FIS, TAL | Lo mismo por módulo; TER además `versionAnterior` y resolución por campo (§9.1) | §7.2, §9.1 | su `Modulos/<mod>/**` | ídem; módulo libre | Sonnet | — |
| V1A-K1 | CORE: exportador de línea base (usuarios sin contraseña de mostrador, roles, sucursales, series, parámetros); `ISeccionDeVersion` del ámbito `empresa` para CORE; quitar `uq_core_organizacion_nombre` (T-j); zona horaria por sucursal (T6); prefijo de serie único por empresa al publicar | §5, §6 (efectos), §10 | `Modulos/Core/**`; `core/00nn_*`; `Pruebas/*/Core/Sincronizacion*` | SYN-04 | Sonnet, 2R | exportar el resumen de la contraseña |
| V1A-K2 | Escritura cerrada: rutas que modifican un dato del central → 409 `syn.dato.lo_administra_el_central` con el central activo (metadato de ruta y canal) | §5 | `Anfitrion.Sucursal/Canal/**`; `Compartido/Rutas/**`; rutas de CORE, CAT, VEN (descuentos) que lo declaran | SYN-05; K1 | Sonnet, 2R | ruta de escritura sin metadato |
| V1A-L1..L3 | Licencias, pasos 1 a 5 (sin central): formato y firma; derechos; reloj; archivo; topes en altas | SPEC-SYN-004 §13 | `Modulos/Core/**`; `core/00nn_*`; pruebas Core `Licencia*` | carril K libre; N3 de SYN-004 «pendiente de dato» | Sonnet, 2R | las de SYN-004 §12 |
| V1A-CAT / AUT / VEND | `ISeccionDeVersion` (catálogo y precios en `empresa`; automotriz por diferencias; descuentos) | §8.5 | su `Modulos/<mod>/**` | SYN-05 | Sonnet | activar precio antes que su producto |
| V1A-I1 | Instalador: `--unirse <código>` (llama a `enlazar-central`), subir la época al restaurar | §14 instalador; SPEC-INS-001 | `instalador/**` | SYN-01 (unirse), SYN-08 (época) | Sonnet | — |
| V1A-I2 | Paquete del central para Linux (sin hospedaje real; solo se construye y se prueba en CI) | §14; DEC-138 | `instalador/**`; workflow del instalador | SYN-02 | Sonnet | — |
| V1A-P1..P4 | Portal (SYN-003 §11 orden 1-5): acceso con segundo factor y sesión; aislamiento; organizaciones, sucursales y código de enlace (ruta que llama al caso de uso de SYN-01); estado; tablero «Hoy» | SPEC-SYN-003 | `Anfitrion.Central/Portal/**`; `Modulos/Core/**` (tablas `core_*` del portal; carril K); REP | SYN-02; carril K | Opus en P1, 2R | las de SYN-003 §10 |

Las fichas de SYN-01 a SYN-04 están en esta carpeta (`ficha-SYN-01.md` a `ficha-SYN-04.md`). Las demás
se detallan cuando la anterior esté en revisión.

## Demo de la ola (pasa o falla)

En la CI: un central simulado y dos sucursales ficticias en proceso; una sucursal se enlaza en modo
`adoptar`, sube su línea base, vende con la red cortada al azar y, al volver la red, los totales del central
coinciden con los de la sucursal sin repetidos (CP-SYN-60 reducido). Nada de hospedaje real (DEC-138).

## Advertencias comunes a todas las iteraciones

- **Contadores, huellas, rutas, series y permisos.** Al agregar permisos, rutas, tablas, migraciones,
  series o eventos se actualizan las pruebas que los cuentan: `Pruebas/Arquitectura/Cuentas/Cuentas*`
  (y `CuentasPorModuloPruebas`), `ModulosDeNegocioPruebas` (lee `permisos.md` y `catalogo-api.md` §7),
  `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas` (rutas negadas con
  el módulo apagado), `CanalDePeticionesPruebas` (`SegundoPermisoPorRuta`), los contadores de
  `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1` (migraciones y series) y las pruebas que
  cuentan migraciones (confirmar con `git grep` al lanzar). Son «mecánicos permitidos» de la reserva
  (patrón de IT-404). Reconciliar con `main` antes de entregar.
- **CI.** Las pruebas en `Pruebas/Integracion/Sincronizacion/**` caen solas en el grupo «sincronizacion»
  de `.github/workflows/backend.yml`: no se toca. Si una iteración necesita otro grupo, se detiene y avisa.
- **Carreras deterministas con barrera** (lección IT-398): toda prueba de concurrencia sincroniza a los
  participantes con `TaskCompletionSource`/`Barrier` o un candado sostenido a propósito, nunca con
  `Task.Delay` ni a la suerte; afirma el resultado exacto (una 201 y una 422, una fila).
- **MySQL compartido** (L64, L65): el arnés crea a lo más una base de central por clase de prueba y la
  borra al terminar; `SET SESSION`, nunca `SET GLOBAL`.
- **SYN no conoce el giro** ni las tablas de otros módulos: todo dato de negocio pasa por los contratos
  de §7.2. Los datos de prueba son ficticios.
