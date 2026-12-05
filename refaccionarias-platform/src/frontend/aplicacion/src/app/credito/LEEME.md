# Crédito y cobranza (pantallas de FIN)

SPEC-FIN-001 (§5.1 y §14). Servidor: `Modulos/Finanzas`. Carga diferida; nada va en el paquete inicial.

## Rutas y permisos

Ver `rutas.ts` y `permisos.ts`: por cobrar, estado de cuenta, abonos, saldos a favor, líneas de crédito y saldos iniciales
(`fin.saldo_inicial.cargar`).

## Contratos que usa

- `@nucleo/finanzas`: tipos, mensajes y `FinanzasServicio`. `OrigenDeCartera` (marca de saldo inicial) vive ahí.
- `comun-fin.ts`: utilidades y, todavía, los tipos y el servicio de las cargas de saldos iniciales (`/fin/saldos-iniciales`).
- El dinero entra y sale por caja: `/pos/cobros` y `/pos/reembolsos`, con el controlador de cobro de `../ventas`.

## Tablas y bloqueos

La interfaz no toca tablas. Saldos, disponible y vencido los calcula el servidor; aquí no se recalculan.

## Trampas

- `documentoVentaId` es nulo en un saldo inicial: ninguna pantalla puede suponer que hay una venta ni enlazarla.
- La marca se pide con `marcaDeSaldoInicial(x, folio)`; los documentos abiertos del estado de cuenta no traen `origen`.
- En la reversa de partida viaja la versión de la partida, no la de la carga.
- Un abono con respuesta perdida no se vuelve a cobrar: se repite el mismo envío o se consulta.
- Reversa de abono (IT-283): pagos con `GET /pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono`; envío a `POST /pos/reembolsos` con `tipo: 'abono'`. En Abonos la columna de acciones lleva `peso: 2` (Reimprimir y Revertir); con 1, a 1280 px «Revertir» no recibía el clic.
- Pruebas: `datos-de-prueba.ts` (todo inventado); `ng test --include 'app/credito/**/*.spec.ts'`.
