# Ver lo que se debe y el estado de cuenta

## Para qué sirve

Para revisar los documentos por cobrar, los vencidos, y entregar al cliente su estado de cuenta impreso.

## Quién lo hace y qué permiso necesita

Con Administrar líneas de crédito, ver documentos por cobrar y estados de cuenta <!-- permiso: fin.credito.administrar --> se ven todos los clientes. Con solo Registrar abonos, consultarlos y ver saldos a favor <!-- permiso: fin.abono.registrar --> se consulta un cliente a la vez.

## Antes de empezar

- Para el estado de cuenta, sepa de qué cliente es.

## Pasos

### Lo que se debe

1. En **Crédito**, elija **Por cobrar** (`/credito/por-cobrar`). Es la primera pestaña.
2. Filtre por **Cliente**, **Estado** (**Todos**, **Abierto**, **Saldado**, **Cancelado**) y **Vencimiento** (**Todos** o **Vencidos**). Salen primero los más antiguos.

   ![Documentos por cobrar con su vencimiento](imagenes/01-por-cobrar.png)

### Estado de cuenta

1. En **Crédito**, elija **Estado de cuenta** (`/credito/estado-cuenta`).
2. Elija al **Cliente**. Si quiere un periodo, escriba **Desde** y **Hasta** como año, mes y día (AAAA-MM-DD).
3. Oprima **Consultar**.

   ![Estado de cuenta de un cliente](imagenes/04-estado-de-cuenta.png)

4. Verá su crédito, **Saldo inicial**, **Saldo final**, **Saldo a favor**, **Crédito disponible**, lo vencido, los movimientos y los **Documentos abiertos**.
5. Oprima **Imprimir** para entregarlo. Se imprime lo consultado, con el periodo que escribió.

Si cambia el cliente o las fechas, debe oprimir **Consultar** otra vez.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija primero al cliente: con su permiso solo se consulta lo de un cliente a la vez.» | No ha elegido cliente | Elíjalo |
| «Escriba las fechas como AAAA-MM-DD.» | La fecha está mal escrita | Corríjala |
| ««Desde» no puede ser posterior a «Hasta».» | El periodo está al revés | Cambie las fechas |
| «No se pudo imprimir. El estado de cuenta sigue aquí: vuelva a intentarlo.» | No salió la impresión | Oprima **Imprimir** otra vez |

## Relacionado

- [Registrar un abono](03-registrar-y-revertir-abonos.md)
- [Referencia: Por cobrar](referencia.md#por-cobrar)
