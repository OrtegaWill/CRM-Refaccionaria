# IT-224 — Revisión acotada (ciclo 1 de 2, 2026-12-04)

Commits 80680e74, 94d42358 y 71d58aea. Solo lectura: sin compilar ni correr pruebas.

## Veredicto: PASA (la fusión sigue condicionada a la CI en Linux y Windows)

- Reserva: todos los archivos del cambio están en la ficha.
- CM-1: INV y FIN declaran `IProcesosAbiertos` con `empresa_id` parametrizado y de todas las sucursales; cancelar, calcular y registrar devolución responden 422 antes de pedir autorización; los `!` posteriores quedan cubiertos (saldo a favor ya tenía guarda en `DevolverVenta.cs`). Repetir una cancelación hecha sigue en 200.
- RP-1: usa `filaId`; `ReposicionPruebas.cs:48` lo comprueba con alta y cambio.
- Pruebas: un literal propio por estado y por código; sin bloqueantes.

## Bloqueantes

Ninguno.

## Dudas del programador

1. Código de error: su lugar es `Ventas.Dominio/ErroresVentas.cs` ("todos los códigos de VEN en un solo archivo"), junto a `CreditoModuloNoDisponible`. No cambia el comportamiento.
2. Ajustes `solicitado`: no contarlos es conforme. SPEC-CORE-002 §6.4 no enumera procesos, arquitectura-modular §6 nombra turnos, órdenes y traspasos, y la auditoría deja el resto al coordinador. El ajuste que nace de un traspaso cerrado no mueve existencia (DEC-122 punto 3). Un ajuste manual pendiente tampoco la ha movido, pero queda sin resolver mientras INV esté apagado: se recomienda que el coordinador decida si se agrega. Negativos pendientes: conforme no contarlos; se regularizan solo con una entrada futura (SPEC-INV-001 §7), no tienen acción de cierre y podrían impedir apagar INV indefinidamente.
3. Traspaso `recibido` sin cerrar: correcto que cuente. En procesos-inventario §4 el final es `Cerrado`, y `Traspasos.cs:587` permite cerrarlo desde `recibido`, así que no deja al módulo sin salida.
4. Consulta sin bloqueo: carrera real y ajena al criterio de CM-1; anotar como deuda.
5. Repetición con INV apagado sin lista de movimientos: aceptable.

## Menores (para el coordinador, ampliando la reserva)

- `Ventas.Aplicacion/CancelarVenta.cs:305`: mover `ven.inventario.modulo_no_disponible` a `Ventas.Dominio/ErroresVentas.cs`.
- `docs/04-architecture/catalogo-api.md:910`: el código nuevo no está en la lista de Ventas.
- `Ventas.Contratos/DeclaracionVentas.cs:111`: el texto de degradación sin INV no dice que las ventas que movieron inventario no se cancelan ni se devuelven.

## No verificado

Compilación, pruebas, mutaciones y CI (sin push ni PR). Las cifras locales son las que reporta el programador. Las bases de prueba que pudieron quedar de corridas cortadas no se revisaron.

Limpieza: sin procesos ni contenedores propios.
