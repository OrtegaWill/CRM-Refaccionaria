# Definition of Done

Fase 4 — 2026-11-29 — Estado: PROPUESTO

Condiciones para dar por terminada una historia. Complementa el reparto de la estrategia de agentes [D-03]: el programador asignado entrega, el revisor comprueba esta lista, el aprobador decide, y la aceptación final es humana.

## 1. Historia terminada

| # | Condición | Quién la comprueba |
|---|---|---|
| 1 | Todos sus criterios de aceptación pasan como pruebas automáticas | Revisor |
| 2 | Cada regla de negocio que aplica tiene al menos una prueba que la ejercita, incluido el caso en que se incumple | Revisor |
| 3 | Las excepciones y la recuperación de su caso de uso están probadas | Revisor |
| 4 | Las pruebas existentes siguen pasando | Integración continua |
| 5 | Las pruebas de arquitectura pasan: sin referencias prohibidas entre módulos; el núcleo no menciona el giro | Integración continua |
| 6 | Toda operación nueva de la API declara su permiso y tiene prueba de acceso denegado y de aislamiento por empresa y sucursal | Revisor |
| 7 | Toda operación de escritura acepta clave de idempotencia y tiene prueba de repetición | Revisor |
| 8 | Las acciones sensibles dejan bitácora, comprobado con prueba | Revisor |
| 9 | Si hay cambios de esquema: van como migración; la base vacía llega al esquema; la versión anterior migra | Integración continua |
| 10 | Las operaciones sincronizables publican su evento en la misma transacción | Revisor |
| 11 | El contrato de la API coincide con la especificación; la descripción generada está actualizada | Revisor |
| 12 | La interfaz funciona en los dispositivos objetivo y con teclado donde la historia lo exige, y sigue `04-architecture/diseno-interfaz.md` (tokens y componentes de la biblioteca `ui`, sin valores sueltos) | Revisor |
| 13 | Los mensajes de error dicen qué pasó y qué hacer; no hay textos técnicos sin traducir | Revisor |
| 14 | Sin secretos, datos fiscales reales ni datos personales reales en el código, las pruebas o los registros | Análisis automático y revisor |
| 15 | Sin hallazgos altos o críticos del análisis estático y de dependencias | Integración continua |
| 16 | La especificación está actualizada con lo que realmente se construyó; las desviaciones se tramitaron como cambio | Aprobador |
| 17 | La matriz de trazabilidad tiene la historia enlazada a su código y a sus pruebas | Aprobador |
| 18 | El revisor emitió su lista de verificación sin fallos | Revisor |
| 19 | El aprobador la marcó como aprobada | Aprobador |
| 20 | El cambio solo toca los archivos reservados de su iteración; la reserva queda liberada al integrar la rama (`10-sdd/metodologia-sdd.md` §4) | Revisor y coordinador |

El revisor no corrige: devuelve la lista exacta de fallos [D-05 §9].

## 2. Reglas duras heredadas de las fuentes

La lista de revisión de D-05 §9 se conserva completa y se ejecuta en cada historia que toque esas áreas:

1. Toda consulta de operación filtra por empresa y sucursal.
2. La existencia se calcula por movimientos; no se edita.
3. El descuento aplica solo el mayor, uno por línea, y registra tipo, porcentaje, monto y autorizador.
4. La venta en negativo está bloqueada salvo permiso expreso registrado.
5. El folio es consecutivo por sucursal y serie, sin duplicados.
6. Toda acción sensible queda en bitácora con usuario y hora.
7. La venta guarda copia de nombre, número y precio.

Y se agregan las del taller:

8. Ninguna refacción sale sin línea autorizada.
9. El cobro de una orden no mueve inventario.
10. Una orden no se cierra con condiciones pendientes.
11. El documento comercial de una orden se genera una sola vez.

## 3. Épica terminada

- Todas sus historias M y S de la entrega están terminadas, o las S pendientes tienen decisión expresa del dueño del producto.
- Las pruebas de integración de la épica pasan (`09-testing/pruebas-integracion.md`).
- La ficha del módulo está al día.

## 4. Entrega terminada

Se cumple `10-sdd/checklist-liberacion.md` y el cliente de validación firma el acta de aceptación con la plantilla existente [D-13].

## 5. Lo que "terminado" no significa

- No significa aceptado por el cliente: eso ocurre por entrega.
- No significa desplegado en la sucursal: eso lo cubre la lista de liberación.
- Una historia con un criterio de aceptación sin pasar no está "casi terminada": no está terminada.
