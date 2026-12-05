# IT-293 — Revisión (dinero, concurrencia y migración, DEC-170; ciclo 1 de 2)

**Veredicto: PASA.** Commits `b22b2564`, `2d6ffab4` (merge con `main`) y `b8605461`; base `1c300a18`.

- **Reserva:** PASA. Los 8 archivos están en FIN saldos iniciales, la migración `fin/` y sus pruebas, más la ficha. **Aparte:** el commit `abd581bc` (SPEC-FIN-001 §14.3, `catalogo-tablas.md` y `diccionario-datos.md`) llegó después del encargo. Esos archivos no están en la reserva de la ficha, y el propio reporte los da como fuera de ella. Si el coordinador no amplió la reserva, decide él. El texto que agrega coincide con el código.
- **Migración `fin/0005`:** PASA. Es aditiva: una tabla nueva, sin llenado, que no toca datos. Las reversas ya hechas en una instalación no tienen fila. Su repetición la sigue detectando `RepetidaAsync` (`SaldosIniciales.cs:1217`), que lee las partidas y la carga después del candado de la carga (`:1056-1057`). Una operación vieja da 409 antes de llegar al INSERT. La huella está en `CuentasDeFinanzas.cs`. Las pruebas de `Migraciones` pasan.
- **Unicidad e idempotencia:** PASA. El INSERT va tras `ExigirAsync` y antes de cualquier efecto (`:1131-1142`). Su llave primaria `(empresa_id, operacion_id)` hace esperar a la segunda reversa. La que pierde responde 409 `operacion_repetida` con el registro de la ganadora, y se revierte entera con su autorización sin usar (R13, aserciones en las 3 combinaciones). Repetir la misma operación sobre la misma carga se serializa con `FOR UPDATE` de la carga y la consulta previa (R9). Quitar el `catch` del UPDATE de la carga es seguro: la llave de `fin/0004` ya no se alcanza.
- **Interbloqueos:** PASA. Antes del INSERT cada reversa solo tiene filas propias: candado del cliente en orden, carga, partidas, documentos, saldos a favor y su autorización. Si dos cargas comparten cliente, se serializan en el candado. Después del INSERT, la ganadora no pide nada que tenga la que espera. La prueba lleva a las dos a la espera a la vez (`esperando == 2`).
- **Aislamiento:** PASA. `empresa_id` está en la llave primaria y en la consulta. La sucursal y el usuario salen de `actor`.
- **Pruebas (MySQL compartido, con candados):** `SaldosInicialesPruebas` y `Migraciones`, 68/68. Una primera corrida falló por conexión, porque reiniciaron el contenedor compartido. La repetí en limpio.
- **Mutaciones (2/2 mueren por aserción, no por cuelgue):**
  - sin INSERT en la tabla de operaciones: R13 falla en sus 3 casos, las dos reversas responden 200;
  - la perdedora relanza la llave repetida: R13 falla en sus 3 casos con ERR-INTERNO.
- **Menor (no bloquea):** si la reversa que insertó falla después y se revierte, y esperaban 2 o más con la misma operación, InnoDB puede elegir a una como víctima de interbloqueo y responder 500. No duplica dinero, y no hay reintento por interbloqueo en el núcleo.
- **No verificado en local:** Release completo, formato, Arquitectura y la batería completa. Quedan para la CI.

Limpieza: sin procesos ni contenedores propios.
