# IT-192 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (lectura de `08d3934c`, `d6b50008`, `07f1ac51`; sin compilar ni correr pruebas). Sin bloqueantes. `V` = `app/ventas`, `C` = `app/credito`.

- **Reserva:** PASA. Los tres commits y el cambio propio de la rama solo tocan archivos reservados y la ficha.
- **T1** (`V/cobro.ts:391`): PASA. `desconocido` deja la fase anterior o aparta la entrada; `enElAire` se libera en `finally`; nada queda colgado. Prueba CP-POS-56 nueva.
- **T2** (`C/reversa-abono.ts:235`): PASA. Operación y pagos nuevos al cambiar la sesión; la prueba compara cuerpos y diario.
- **T3** (`C/abono-formulario.ts:596`, `V/pendientes.ts:229`): PASA. La lectura tardía sale por la rama de fallo de `ofrecerAnticipos`, sin más peticiones ni diálogo; `ocupado` lo repone el cambio de sesión.
- **T4** (`C/abono-formulario.ts:345`): PASA. Consulta cada entrada, corta por vigencia y bloquea mientras quede una en duda. Las dos guardas de anticipos tienen prueba.

## Menores (no bloquean)
1. `V/cobro.ts:384-391`: un envío que sale y termina sin respuesta durante la consulta no se ve en ninguna de las dos miradas; un 404 daría `no`. Ventana muy estrecha.
2. `C/abono-formulario.ts:376-378`: si durante el ciclo se resuelve con «Consultar» otra entrada apartada como registrada, `terminar` sale temprano y el abono del ciclo no se muestra ni se notifica.
3. `C/abono-formulario.ts:381-383`: si no se puede leer el abono y el panel se cierra, es posible que se pierdan las notificaciones de los demás (no verificado).
4. `C/reversa-abono.ts:235`: si reingresa la misma persona, la protección contra doble reembolso queda en el servidor (`fin.abono.ya_revertido`, que la pantalla ya trata); servidor no verificado aquí.

## No verificado
Pruebas, lint, build y las 9 mutaciones declaradas (encargo de solo lectura). El bloqueo de `ajuste-formulario-envio.spec.ts` que cita la ficha parece atendido por `0b29f7a4`, ya unido en `d99ff65a`; falta confirmarlo con la CI en verde antes de integrar.

Limpieza: sin procesos ni contenedores propios.
