# IT-327 — Revisión acotada (commit be4aac11, solo pruebas)

**Veredicto: PASA** para AC-CORE-06, AC-COM-01 y AC-SYN-01. **AC-TER-01: no verificado** (omitido con motivo; no cuenta como aceptado).
Por lectura: no se corrió compilación ni integración. Sin mutaciones.

Rutas bajo `refaccionarias-platform/src/backend/Pruebas/Integracion/`.

- Exclusividad: PASA. Cuatro archivos nuevos `CriteriosLiteralesE1*.cs` y la ficha; todo en la reserva.
- AC-CORE-06: PASA. `Ventas/CriteriosLiteralesE1VolumenPruebas.cs:20-53`: 5 PCs, 50 ventas lanzadas a la vez, folios S1V-000001 a 000050 exactos, siguiente 51, 10 por terminal. Un folio repetido o con hueco la rompe.
- AC-COM-01: PASA. `Compras/CriteriosLiteralesE1ComprasPruebas.cs:17-34`: 20, 12, existencia 12, pendientes 8; 9 más da 428 `com.recepcion.autorizar` por 1 y nada entra. Si se aceptara el exceso, falla.
- AC-SYN-01: PASA. `Sincronizacion/CriteriosLiteralesE1SincronizacionPruebas.cs:26-43`: usuario válido, sin equipo y con equipo desconocido; inicio de sesión, cálculo y venta dan 403 `core.sesion.dispositivo_no_autorizado`, sin documento, folio ni salida; el equipo enrolado sí vende.
- AC-TER-01: `Skip` justificado, con motivo en el atributo y en el comentario (`Terceros/CriteriosLiteralesE1TercerosPruebas.cs:11-15`). Escenario y RFC literales. Las aserciones posteriores al 403 (línea 31 en adelante) nunca han pasado: correrlas al quitar el `Skip`.

## Defecto declarado: CONFIRMADO (sin corregir)

- `docs/02-requirements/permisos.md` §3.1 (línea 56): `ter.tercero.editar` VE = L.
- `Modulos/Terceros/Terceros.Contratos/DeclaracionTerceros.cs:50`: sembrado solo en Administrador, Gerente, Supervisor y Administrativo.
- `Terceros.Api/RutasDeTerceros.cs:33-34`: `POST /terceros/{id}/roles` exige ese permiso. AC-TER-01 pide permitirlo al vendedor.

Para decidir: `permisos.md` línea 62 limita la L a datos de contacto (sin condiciones ni crédito), y agregar un rol no es claramente un dato de contacto; sembrar el permiso entero daría más que la L. También CO = L en la matriz y Comprador no lo trae. Inactivar y bloquear el tercero tienen permiso propio (DEC-115), así que no se abrirían al sembrarlo.
