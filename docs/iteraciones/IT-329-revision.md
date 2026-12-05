# IT-329 — Revisión (dinero, DEC-170; cubre la acotada)

## Ciclo 2 de 2 (d210b0f6): **PASA**

- **Cambio:** `cobro.spec.ts` (prueba «un cobro que sale mientras se pregunta a los candados no queda pisado») y la ficha. Los dos archivos están reservados.
- **Pruebas filtradas** (`cobro.spec` y `diario-de-cobro.spec`, con `flock angular.lock`): pasan 72 de 72.
- **Mutación mC** (borrar la guarda de `cobro.ts:418`): **muere** por el motivo correcto. `expectNone` encuentra la consulta de la entrada recuperada que sale con el envío en vuelo, la prueba falla limpio y no se cuelga. Además, la prueba comprueba que la sonda usa la clave del envío en vuelo.
- Los menores del ciclo 1 (puntos 4, 5 y 8) quedan como observaciones. El 8 (`recuperarAbandonadas`) va a una iteración propia.

Limpieza ciclo 2: sin procesos ni contenedores propios.

## Ciclo 1 de 2

**Veredicto: FALLA** por una guarda de dinero que ninguna prueba cubre. No encontré ninguna secuencia que cobre dos veces. HEAD b6752e5e, base `origin/main` 46f51e65 (actualizada).

1. **Reserva:** PASA. Los 5 archivos del diff están en la ficha.
2. **Bloqueante:** `cobro.ts:418` (`if (this.envio.porConfirmar() || [...].includes(this.fase())) return;` después de `await this.reclamar`). Si se borra, las 71 pruebas siguen pasando (mutación mC sobrevive). Sin esa línea, un envío que sale mientras se pregunta a los candados queda pisado: `ultimo` y `claveEnviada` pasan a la entrada recuperada con el envío en vuelo. Falta una prueba que lance un cobro durante el `await` de `recuperar` y compruebe que la clave del envío en vuelo no cambia.
3. **Pregunta central:** no encontré ninguna secuencia que cobre dos veces.
   - **Dos pestañas que sobreviven:** el candado `pos-toma-de-cobro:<doc>:<dueña>:<clave>` (`diario-de-cobro.ts:145,160`) se sostiene mientras vive la pestaña que tomó, así que una tercera no lo toma (spec :311; la mutación mB, que suelta el candado, muere).
   - **Recarga:** el `ifAvailable` sobre el candado de la dueña (`:149`) impide quitárselo si volvió (spec :325). Si la pestaña que reclama tiene ese candado justo mientras la dueña recarga, la dueña arranca como duplicada y muestra «otra pestaña».
   - **Pestaña congelada:** conserva su candado, así que no se toca, ni con el latido vencido (spec :272).
   - **Sin sonda, sin Web Locks o con candados que no contestan:** sigue la espera de 3 minutos (spec :287, :296, :336).
   - **Envío de la pestaña cerrada que sigue en camino:** solo se toma sin esperar si hay sonda, y la sonda cierra la clave.
4. **Menor:** en `diario-de-cobro.ts:166-167` se vuelven a revisar la dueña y la clave dentro del candado. Si se quitan, sobrevive (mA). Hoy sobra, porque el candado de toma lleva la clave en el nombre; conviene probarla o explicarla.
5. **Menor:** `cobro.ts:408-412`. En la rama «mía» de `recuperar` no se espera `pestanaDisponible()`. Si la pestaña acaba de recargar, dos pestañas podrían consultar la misma entrada. No cobra doble: es la misma clave y solo se consulta o se sondea. No se probó en un navegador.
6. **Alcance:** parcial frente a H2, como declara la ficha. A7, abonos, reversas y anticipos siguen esperando 3 minutos, así que H2 sigue abierto.
7. **Pruebas filtradas** (`cobro.spec` y `diario-de-cobro.spec`, con `flock angular.lock`): pasan 71 de 71.
8. **`operacion-con-diario.ts:368-381` (`recuperarAbandonadas`, ya está en main):** la carrera es real. Después de `await pestanaViva`, la llamada `tomar(id, _, true)` no revisa al dueño, así que dos pestañas sobrevivientes toman la misma entrada y la consultan (abonos, reversas y anticipos). **Hoy no hay cobro doble:** ninguna vuelve a enviar con otra clave, y la sonda cierra la clave. El daño queda en el diario: la pestaña que pierde no puede borrar la entrada, porque `resolver` filtra por dueño, y deja un aviso o el corte bloqueado hasta que venza el latido. Debe corregirse en una iteración propia, con el mismo patrón de candados.
9. No hay secretos ni datos reales, y las fronteras entre módulos no cambian.

Limpieza: sin procesos ni contenedores propios (copia temporal y worktree borrados).
