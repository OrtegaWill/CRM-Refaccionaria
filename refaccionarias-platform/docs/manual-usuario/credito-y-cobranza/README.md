# Crédito y cobranza

## Para qué sirve

Para dar crédito a un cliente, venderle a crédito, recibir sus abonos, entregarle su estado de cuenta y pasar al sistema lo que ya debía antes de empezar a usarlo.

## Quién lo hace y qué permiso necesita

Cada tarea pide su propio permiso. Los nombres se ven así en **Administración**, en la pantalla de roles.

| Permiso | Para qué |
|---|---|
| Administrar líneas de crédito, ver documentos por cobrar y estados de cuenta <!-- permiso: fin.credito.administrar --> | Asignar o cambiar el crédito y ver lo que deben todos los clientes |
| Registrar abonos, consultarlos y ver saldos a favor <!-- permiso: fin.abono.registrar --> | Abonos, saldos a favor y, de un cliente a la vez, lo que debe |
| Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> | Registrar, revertir y reimprimir abonos (el dinero pasa por la caja) |
| Autorizar una venta a crédito sin disponible o con saldo vencido, hasta el límite del rol <!-- permiso: fin.credito.autorizar_excedente --> | Autorizar la venta que se sale del crédito |
| Autorizar la reversa de un abono <!-- permiso: fin.abono.autorizar_reversa --> | Autorizar que se revierta un abono |
| Cargar saldos iniciales de cartera, consultarlos y pedir su reversa | Cargar saldos iniciales |
| Autorizar la reversa de saldos iniciales | Autorizar que se revierta una carga o una partida |

## Antes de empezar

- El cliente debe estar dado de alta como cliente.
- Para recibir o devolver dinero necesita su turno de caja abierto.
- La sección **Crédito** está en el menú. Cada pestaña aparece solo si usted tiene el permiso que la habilita.

## Pasos

Elija la tarea que va a hacer:

1. [Dar crédito a un cliente](01-dar-credito.md)
2. [Vender a crédito y qué pasa al rebasar el límite](02-vender-a-credito.md)
3. [Registrar un abono y revertirlo](03-registrar-y-revertir-abonos.md)
4. [Saldos a favor](04-saldos-a-favor.md)
5. [Ver lo que se debe y el estado de cuenta](05-estado-de-cuenta-y-por-cobrar.md)
6. [Cargar saldos iniciales](06-cargar-saldos-iniciales.md)

La [referencia por pantalla](referencia.md) explica cada botón, campo y atajo.

## Si algo sale mal

Cada tarea tiene su tabla de mensajes. Si ve un botón **Reintentar** junto a un aviso, oprímalo para volver a pedir la información.

## Relacionado

- [Referencia por pantalla](referencia.md)
