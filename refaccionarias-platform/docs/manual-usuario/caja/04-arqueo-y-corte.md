# Hacer el arqueo y el corte del día

## Para qué sirve

El arqueo es un conteo sin cerrar. El corte cierra el turno.

## Quién lo hace y qué permiso necesita

El cajero, con **Hacer arqueos y el corte del turno**. <!-- permiso: pos.corte.realizar -->

## Antes de empezar

- Resuelva cobros, anticipos y movimientos sin confirmar.

## Pasos

1. Para contar sin cerrar, en **Mi turno** seleccione **Arqueo**. Escriba lo **Contado en** cada forma de pago y seleccione **Registrar arqueo**. No verá cuánto debería haber.
2. Para terminar, seleccione **Cerrar turno (corte)**.
3. Escriba lo contado en cada forma de pago y, si quiere, **Observaciones (opcional)**. **Enter** pasa al campo siguiente.

   ![Formulario del corte](imagenes/07-corte.png)

4. Seleccione **Cerrar turno**. Si dejó formas vacías, confirme: se declaran en cero.
5. Aparece **Turno cerrado** con **Esperado**, **Contado** y **Diferencia** por forma de pago. Seleccione **Listo**.

Después del corte ya no puede cobrar con ese turno.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No se puede cerrar el turno mientras una operación de dinero no esté confirmada: podría registrarse después del corte.» | Hay algo sin confirmar. | Resuélvalo donde indica el aviso. |
| «Ese corte ya estaba registrado.» <!-- error: pos.corte.ya_registrado --> | Ya se hizo. | Revise el turno. |
| «El turno ya no está en un estado que permita esta acción.» <!-- error: pos.turno.transicion_invalida --> | Cambió el turno. | Actualice la pantalla. |
| «Usted dejó» y el número de documentos «pendientes de cobro. Cóbrelos o cancélelos con autorización.» | Quedaron pendientes. | Cóbrelos o cancélelos. |

## Relacionado

- [Diferencia en el corte](05-diferencia.md)
