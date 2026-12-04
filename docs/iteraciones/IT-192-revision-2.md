# IT-192 — Segunda revisión (DEC-170, dinero)

Revisor, 2026-12-04. Solo lectura de 08d3934c, d6b50008 y 07f1ac51; sin compilar ni correr pruebas.

**Veredicto: PASA** (con 3 observaciones no bloqueantes).

- Exclusividad: PASA. Los 9 archivos están en la reserva (`cobro*`, `pendientes*`, `anticipos.spec`, `abono-formulario*`, `reversa-abono*`).
- T1 `cobro.ts:391`: PASA. El 404 con envío en el aire antes **o** al llegar la respuesta queda `desconocido`; prueba CP-POS-56 en `cobro.spec.ts`.
- T2 reversa, `reversa-abono.ts:235-236`: PASA. Al cambiar la sesión, `descartar()` deja la entrada de la persona anterior en el diario
  (`cobro.ts:337`, no la borra) y sigue consultable por su pago; la prueba comprueba las dos entradas (A y B) en el diario.
  Doble reversa: imposible, el servidor la rechaza con `fin.abono.ya_revertido` (prueba concurrente `ReversaPruebas.cs:77`) y la pantalla
  la trata como hecha (`reversa-abono.ts`, `alResponder`). El identificador nuevo evita que B reescriba la anotación de A.
- T4 `recuperar` del abono, `abono-formulario.ts:345-383`: PASA. No adopta el id de una entrada en duda (el `abonoId` nuevo no se reutiliza);
  cualquier apartada mantiene `bloqueado` (`:286`), así que no hay segundo cobro; corte por vigencia en cada vuelta (`:363`). Pruebas de dos
  entradas, registrado + no registrado y destruido a media consulta.
- T3 comprobante (`abono-formulario.ts:596`) y anticipos tardíos (`pendientes.ts:229-244`): PASA; un fallo hace que `ofrecerAnticipos`
  devuelva `{cobrar}` y el llamador corta por vigencia (`pendientes.ts:219`).

Observaciones (no bloquean, al coordinador):
1. `abono-formulario.ts:379-381`: con dos o más abonos registrados solo se muestra el primero; los otros quedan solo en una notificación,
   sin comprobante desde aquí. No se pierde dinero (están en el servidor), pero conviene decir el folio o remitir a la reimpresión.
2. `abono-formulario.ts:376-377`: si uno quedó registrado y otro sigue en duda, la vista de registrado oculta `app-envio-sin-respuesta`
   y no se notifica el que falta. La entrada sigue en el diario y vuelve a bloquear al reabrir; solo falta avisarlo.
3. `cobro.ts:385-391`: un envío del mismo documento que **sale y termina** durante la consulta no se ve en ninguna de las dos lecturas.
   En esta pestaña es improbable (la entrada está tomada); un contador de envíos por documento lo cerraría del todo.

Mutaciones: no se repitieron (solo lectura); el programador reporta 9 muertas.
Fallas ajenas de `inventarios/ajuste-formulario-envio.spec.ts`: fuera de la reserva; el bloqueo de integración lo resuelve el coordinador.
Limpieza: sin procesos ni contenedores propios.
