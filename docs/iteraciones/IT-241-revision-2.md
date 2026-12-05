# IT-241 — Segunda revisión (DEC-170: inventario, costo y permisos)

- **Fecha:** 2026-12-04. **Revisado:** `93ae1f05` (rama `iter/IT-241-com-auditoria`, con `main` `c960b67b` unida). Solo lectura, sin compilar ni correr pruebas.
- **Veredicto: PASA.**

## Comprobaciones

1. **Reserva:** los 10 archivos del diff están en `Modulos/Compras/`, sus pruebas, `catalogo-api.md` (solo la sección COM) y la ficha. PASA.
2. **Bitácora sin costo (CO-4):** `ComprasModulo.cs:30` registra `CamposReservadosDeBitacora(cat.costo.consultar, importeTotalDeCompra, costoUnitarioDeCompra, importeDeCompra)`. `Core.Aplicacion/Transversales/Bitacora.cs:158` oculta por nombre en cualquier nivel (objetos y listas), sin distinguir mayúsculas, así que `lineasCambiadas[].…` también sale `[oculto]`. El otro lector de `core_bitacora` (`ConsultasParaModulos.cs:45`, sin máscara) solo lo usa CAT para sus entidades, no `com_compra`. El `registrar` de la compra no anota costos. La prueba `AuditoriaDeComprasPruebas.cs:174-177` lo comprueba con y sin el permiso. PASA.
3. **Almacén de otra empresa o sucursal (CO-1):** `ContratoDeAlmacenes.cs:14` filtra por `empresa_id` y `sucursal_id` de la sesión; `Compras.cs:93` exige `{ Activo: true }`, así que uno ajeno, inexistente o inactivo da 422 `com.almacen.no_valido`. PASA.
4. **Líneas repetidas (CO-3):** el `INSERT` atrapa solo la llave repetida (`Compras.cs:143`, `Recepciones.cs:307`, `Devoluciones.cs:273`) y devuelve un fallo; `ConexionOperacion.cs:117-132` revierte toda la transacción si el resultado no es correcto (también movimientos de INV de la recepción, porque comparten conexión). La repetición idempotente de una compra se resuelve por huella antes de validar e insertar (`Compras.cs:392`), y al editar líneas se borran las propias antes de insertar, por lo que reenviar los mismos `lineaId` de la compra no da un falso 422. La prueba (`AuditoriaDeComprasPruebas.cs:88-122`) comprueba conteos, existencia y saldos contra movimientos. PASA.
5. **422 sobre compras antiguas con almacén inactivo:** al editar solo se valida si `almacenId` cambia (`Compras.cs:164`); quitar el almacén (nulo) sigue valiendo; la repetición idempotente del alta no se valida de nuevo; recepción, devolución, cancelación y cierre no cambiaron. Probado en `AuditoriaDeComprasPruebas.cs:45-49`. PASA.
6. **CO-2:** al cambiar el proveedor sin `lineas` se revalidan las conservadas (`Compras.cs:158`), con la consulta acotada por `empresa_id`. PASA.

## Menores (no bloquean)

- La prueba de CO-1 usa un identificador inexistente y uno inactivo, pero no un almacén real de otra sucursal o empresa; el aislamiento queda verificado por lectura del contrato de INV, no por prueba.
- Un `lineaId` usado en otra empresa también responde «ya usado» (la llave es global); solo revela que existe un UUID, sin datos.
- Sin INV habilitado no se comprueba el almacén (documentado en `LEEME.md` y en la ficha).

## No verificado

- Compilación, pruebas y mutaciones no se corrieron (encargo de solo lectura); el programador reporta 4/4, 36/36 y las cuatro mutaciones muertas. La batería y `ComprasVolumenPruebas` quedan en la CI.

Limpieza: sin procesos ni contenedores propios.
