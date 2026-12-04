# Análisis de la sesión del coordinador (3 dic 9:55 p.m. a 4 dic 12:10 p.m.)

Medido con `docs/herramientas/medir-agentes.py`; el peso es relativo, no una
factura. Las propuestas no se aplican sin aprobación (DEC-152).

## Cifras

| Medida | Toda la sesión | Desde las 9:40 a.m. |
|---|---|---|
| Parte del coordinador | 25.9 % | 24.6 % |
| Historial promedio del coordinador | 241k (máx. 367k) | 256k (máx. 363k) |
| Agentes que pasaron de 150k | 31 de 211 | 12 de 50 |
| Reparto | releer 55 %, cargar 28 %, escribir 17 % | releer 56 % |
| Modelos | Sonnet 46 % + coordinador 26 %, Opus 28 %, Haiku 1 % | Opus 28 % |

- 21 fusiones de pull request en la sesión; por la mañana, PR 105 a 108
  integrados y 109 en pruebas (IT-142 a IT-164).
- Semana: 93 % a las 9:40 y 97 % a las 11:12.
- 157 árboles de trabajo en el servidor; disco al 59 %.

## Lo que funcionó

- Las revisiones encontraron defectos que la compilación y la CI no vieron:
  pérdida de capturas en el instalador con la CI en verde (IT-155), retiro de
  caja duplicable o dado por no registrado (IT-156, IT-159) y tres pruebas
  que habrían quedado en rojo (IT-157).
- Las auditorías de pantallas, instalador y núcleo produjeron trabajo real.
- Tandas encadenadas: la integración continua se aprovechó sin esperar.
- Exclusividad: sin choques de archivos entre programadores.

## Fallas del coordinador

1. Sesión demasiado larga: cada paso relee unos 250k.
2. Demasiados turnos de aviso y mensajes cortos, contra lo pedido.
3. Al frenar en 95 % pedí cerrar a la carrera: la IT-153 salió sin verificar
   y hubo un ciclo extra.
4. Recomendé dejar la programación para la noche con margen suficiente; hubo
   que pedirlo.
5. Marcar el PR como listo cancela corridas que se ven como fallas.
6. Fichas creadas en `main` que no existen en el árbol del programador: los
   reportes los terminé escribiendo yo.
7. Un lanzamiento masivo sin meta de producto más que gastar cuota.

## Fallas de los agentes

- Pasan los topes de llamadas (IT-161: 84, relevo a las 70; IT-144: ~50 de 40).
- Dejan procesos en segundo plano y «esperan»: cada aviso despierta al
  coordinador.
- Escriben en la raíz del scratchpad y se pisan registros.
- 5 de las iteraciones revisadas tras IT-150 fallaron el primer ciclo
  (155, 156, 157, 159, 160), casi siempre por pruebas o por casos de reintento.
- Entregas sin verificación completa (IT-153, 160, 161).

## Propuestas

| # | Propuesta | Efecto esperado | Costo |
|---|---|---|---|
| P1 | Sesión nueva del coordinador al cerrar cada ola o al pasar de 200k | La mayor: su parte podría bajar de ~25 % a ~10 % (estimación) | Un relevo |
| P2 | Encargos en primer plano, sin «esperar»; verificación larga la corre un guion del coordinador | Menos despertares | Ninguno |
| P3 | Partir iteraciones grandes (servidor y pantalla) | Respetar las 70 llamadas | Más fichas |
| P4 | Guion único «armar, verificar y subir tanda» en `docs/herramientas` | Menos pasos y errores | Una tarea |
| P5 | La ficha se commitea antes de crear el árbol y el reporte va en ella | Reportes completos | Ninguno |
| P6 | Subcarpeta de scratchpad obligatoria por iteración, también en guiones | Sin registros pisados | Ninguno |
| P7 | En el encargo de dinero, lista fija: reintento, sin respuesta, sin diario, sin sesión, cerrar mientras envía | Menos segundos ciclos | Ninguno |
| P8 | Marcar listo antes del último push, o ajustar la concurrencia del flujo | Sin fallas falsas | Una tarea |
| P9 | Auditorías Opus una vez por ola, no en paralelo con el cierre | Menos Opus | Ninguno |
| P10 | Limpieza de árboles de trabajo integrados por Ortega (los agentes no borran) | Orden y disco | Del dueño |

## Reinicio de la sesión

Factible y recomendable ahora: no hay agentes programando. Se conserva todo lo
que está en git, los árboles de trabajo y el punto de control. Se pierde con la
sesión: los recordatorios programados y el vigilante del PR 109. Antes de
cerrar: guardar los documentos sin commit (esperan al PR 109) y escribir el
relevo.
