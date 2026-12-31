# Verificar los saldos

## Para qué sirve

Para comparar el saldo guardado de cada producto con lo que suman sus movimientos, reservas y traspasos, y corregirlo si no coincide.

## Quién lo hace y qué permiso necesita

Para ver la última verificación: consultar existencias. <!-- permiso: inv.existencia.consultar --> Para verificar y recalcular: **Verificar saldos a mano y recalcularlos desde su origen**. <!-- permiso: inv.saldo.recalcular -->

## Antes de empezar

- Si un producto está en un conteo sin terminar, cancele o termine el conteo antes de recalcular.

## Pasos

1. Entre a **Existencias**, pestaña **Verificación de saldos** (`/existencias/verificacion`).
2. Seleccione **Verificar ahora**. Aparece «Verificación terminada».

   ![Verificación de saldos](imagenes/14-verificacion-saldos.png)

3. Si hay diferencias, cada línea muestra **Existencia**, **Reservado** y **En tránsito**, con el estado **Con diferencia** o **Ya coincide**.
4. Marque las líneas y seleccione **Recalcular marcadas**.
5. Revise el antes y el después, escriba el **Motivo** (hasta 200 caracteres) y seleccione **Recalcular**. No se edita ningún movimiento, reserva ni traspaso: solo cambia el saldo guardado.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Marque al menos una línea.» | No marcó ninguna. | Marque una. |
| «Escriba el motivo.» | Falta el motivo. | Escríbalo. |
| «Un producto está en un conteo sin terminar de ese almacén. Cancele el conteo y después recalcule. No se cambió ningún saldo.» <!-- error: inv.verificacion.producto_en_conteo --> | Hay un conteo abierto. | Termínelo o cancélelo. |
| «Lo reservado o en tránsito calculado resulta negativo: revise las reservas y los traspasos. No se cambió ningún saldo.» <!-- error: inv.verificacion.origen_inconsistente --> | Hay datos que no cuadran. | Revise reservas y traspasos y avise a soporte. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Verificación de saldos](referencia.md#verificación-de-saldos)
