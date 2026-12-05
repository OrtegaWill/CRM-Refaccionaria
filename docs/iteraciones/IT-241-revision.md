# IT-241 — Revisión acotada (ciclo 1 de 2)

- **Veredicto: PASA** la revisión estática de `93ae1f05`. Sin bloqueantes.
- **Alcance:** sin compilar ni correr pruebas, por encargo. La rama no está subida y no hay pull request: no se fusiona sin CI en verde (Linux y Windows).

## Comprobado leyendo diff y código
- **Reserva:** los 10 archivos están dentro (`Modulos/Compras/`, sus pruebas, la sección de Compras de `catalogo-api.md` y la ficha). CO-5 no se programó. `main` ya está contenida en la rama.
- **CO-1:** `Compras.cs` valida al crear y solo al cambiar el almacén; `ContratoDeAlmacenes` filtra empresa y sucursal de la sesión. Código `com.almacen.no_valido`, ya listado para Compras.
- **CO-2:** sin `lineas` y con proveedor distinto se revalida `productoProveedorId`, filtrando por empresa.
- **CO-3:** las tres inserciones de línea traducen la llave repetida; un resultado fallido revierte la transacción (`ConexionOperacion.cs`).
- **CO-4:** `ComprasModulo.cs` reserva los tres nombres de costo con `cat.costo.consultar`; CORE oculta en cualquier nivel del JSON. El evento y la bitácora van en la misma transacción.
- **Secretos y datos:** solo datos ficticios.

## Pruebas
`AuditoriaDeComprasPruebas` tiene una prueba por hallazgo, con literales propios y límite de tiempo; CO-3 afirma las cuatro rutas y que no queda nada. Los resultados (4/4, 36/36, 38/38, Arquitectura 349/349) son del programador: **no verificados** aquí.

## Mutaciones (razonadas, no ejecutadas)
1. Quitar el registro de `CamposReservadosDeBitacora`: la muere CO-4 (costos visibles sin permiso).
2. Validar el almacén aunque no cambie: la muere CO-1 (edición con almacén desactivado).
3. Quitar la validación de almacén solo en el cambio: la muere CO-1.

El programador reporta las cuatro correcciones quitadas a la vez, con las cuatro pruebas en rojo.

## Menores (no bloquean)
- `Pruebas/Integracion/Compras/AuditoriaDeComprasPruebas.cs:30`: no se prueba un almacén existente de otra sucursal; el filtro vive en INV y no cambió.
- `SPEC-COM-001` §5.1: falta anotar los dos casos nuevos (propuesta del programador, fuera de la reserva).
- Ya anotado en la ficha: `recepcionId` o `devolucionId` usado en otra sucursal sigue como falla no controlada.

Limpieza: sin procesos ni contenedores propios.
