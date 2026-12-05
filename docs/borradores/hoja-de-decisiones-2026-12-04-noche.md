# Hoja de decisiones pendientes del dueño (2026-12-04, noche)

Borrador de IT-237. **Decidida por DEC-212 (2026-12-04):** N-01 a N-14 con la
opción del texto del §5 (N-04 B; las demás A). N-15 y el §4 siguen abiertos;
no levanta DEC-182 ni aprueba SPEC-FIS-002. Planes: C2 en
`plan-c2-modulo-apagado.md`; N-04 y N-11 en `plan-n04-n11.md` (IT-249). Las
enmiendas se escriben en la iteración que las programa.
Reúne lo que al cierre del 4 de diciembre espera una respuesta del dueño del
producto. Cada punto dice qué pasa, las opciones, la recomendación y qué
bloquea. Al final hay un texto para copiar que acepta por identificador.

Fuentes: `docs/CHECKPOINT.md` (bloques del 4 dic), `docs/aceptacion/AUDITORIA-*-2026-12-04.md`,
fichas y revisiones citadas en cada punto, `docs/borradores/` y el registro de decisiones.
Ya resueltos y fuera de esta hoja: D-20 (DEC-207), R5 y R6 (DEC-209), D-01 a D-34 salvo D-08.

## 1. Seguridad e instalación

**N-01. Respaldo antes de migrar al reinstalar sobre una base con datos** (R1 de `docs/iteraciones/IT-210-revision-2.md`).
- Qué pasa: al instalar «nueva» sobre una base que ya tiene datos (con la confirmación expresa), el instalador migra sin respaldar antes. Si la migración falla a medias, la base queda a medias y la siguiente corrida ya no avisa. Al actualizar sí se respalda.
- Opciones: **A)** respaldar solo antes de migrar, igual que al actualizar (enmienda de SPEC-INS-001 §5.1); **B)** solo avisar en pantalla que se respalde a mano; **C)** dejarlo como está.
- Recomendación: **A**.
- Bloquea: usar el instalador con datos del cliente sobre una base existente.

**N-02. Permisos de la carpeta raíz en Windows** (Instalador A5).
- Qué pasa: en Windows solo algunas subcarpetas quedan protegidas; la carpeta raíz, la de programas, la de la base y la del registro heredan los permisos del disco, que pueden ser más amplios.
- Opciones: **A)** cortar la herencia y restringir también esas carpetas (enmienda de SPEC-INS-001); **B)** dejarlo y documentarlo.
- Recomendación: **A** (gravedad alta).
- Bloquea: la instalación en la PC con Windows del cliente.

**N-03. Autoridad local sin límite de nombres** (IN-1).
- Qué pasa: las PC confían en la autoridad que crea el instalador para cualquier nombre de sitio, durante diez años; es más confianza de la necesaria. La llave sí está protegida.
- Opciones: **A)** limitarla a los nombres y rangos locales de la sucursal (enmienda de ADR-016 o SPEC-INS-001; las instalaciones ya hechas tendrían que volver a confiar en las PC); **B)** aceptar el riesgo y documentarlo.
- Recomendación: **A**, antes de la primera instalación real, cuando aún no hay PC que reconfigurar.
- Bloquea: nada hoy; cuesta más después de instalar en el cliente.

**N-04. Vencimiento del certificado del servidor** (IN-2).
- Qué pasa: vence a los 730 días y solo se renueva si alguien vuelve a correr el instalador. Si nadie lo hace, las PC dejan de abrir la aplicación con confianza.
- Opciones: **A)** solo explicar el procedimiento en el LEEME (programable ya); **B)** A más un aviso visible antes del vencimiento; **C)** B más una tarea programada que lo renueve sola.
- Recomendación: **B** ahora; C se puede pedir después.
- Bloquea: nada hoy; es un riesgo a dos años.

**N-05. Catálogos del SAT en el paquete de liberación** (Instalador M4).
- Qué pasa: el flujo de liberación arma los paquetes sin los catálogos del SAT, porque ese archivo no está en el repositorio. Hoy se agregan a mano con `--catalogos`.
- Opciones: **A)** dejarlo como paso manual escrito en la lista de liberación; **B)** decidir un lugar fijo de donde el flujo los tome.
- Recomendación: **A** para E1; B cuando haya liberaciones frecuentes.
- Bloquea: cerrar M4 y la primera liberación automática completa.

**N-06. Límite a la emisión de desafíos por origen** (SY-1).
- Qué pasa: el servidor no limita cuántos desafíos pide un mismo origen; solo limita los vivos por PC. Puede afectar el inicio de sesión de las PC si alguien insiste. El resumen del módulo dice que sí hay límite.
- Opciones: **A)** limitar por origen con la misma cifra que ya usa la activación; **B)** el dueño fija otra cifra; **C)** no limitar y corregir el resumen.
- Recomendación: **A**. SPEC-SYN-001 no fija cifras: la cifra la aprueba el dueño.
- Bloquea: nada hoy (gravedad baja).

**N-07. Intentos de activación contados solo por origen** (SY-2).
- Qué pasa: DEC-112 y SPEC-SYN-001 dicen «por IP y por código»; el código cuenta solo por IP. Además, la tabla de intentos no se purga.
- Opciones: **A)** contar también por código y purgar los intentos viejos; **B)** enmendar DEC-112 para contar solo por IP.
- Recomendación: **A**.
- Bloquea: nada hoy (gravedad baja).

## 2. Operación y datos

**N-08. ¿Qué cuenta como «operación viva» para no apagar INV?** (dudas 2 y 3 del reporte de IT-224, en su worktree).
- Qué pasa: hoy INV no se puede apagar con traspasos, conteos o reservas abiertos. No cuentan los ajustes «solicitado» (incluido el de un traspaso cerrado con diferencia) ni los negativos pendientes de regularizar. Un traspaso «recibido» sin cerrar sí cuenta.
- Opciones: **A)** sumar ajustes solicitados y negativos pendientes; **B)** dejarlo como está.
- Recomendación: **A**, y confirmar que «recibido sin cerrar» cuenta como abierto.
- Bloquea: nada hoy; la parte ya hecha sigue su revisión.

**N-09. Margen mínimo visible en la bitácora** (reporte de IT-233).
- Qué pasa: la bitácora oculta el costo a quien no tiene `cat.costo.consultar`, pero muestra el porcentaje de margen mínimo. La declaración de ese permiso dice que también hace falta para ver el margen mínimo. IT-158 lo dejó visible a propósito.
- Opciones: **A)** ocultarlo también en la bitácora sin ese permiso; **B)** dejarlo visible y corregir el texto de la declaración.
- Recomendación: **A**, por coherencia; el mecanismo ya existe.
- Bloquea: nada.

**N-10. Resurtido con almacenes inactivos** (RP-2).
- Qué pasa: la sugerencia de resurtido incluye almacenes desactivados.
- Opciones: **A)** excluirlos; **B)** incluirlos.
- Recomendación: **A**, como precisión de SPEC-INV-002.
- Bloquea: nada (gravedad baja).

**N-11. Archivo de una entidad de empresa** (Núcleo 3).
- Qué pasa: un archivo ligado a algo de toda la empresa (por ejemplo, un cliente) solo se ve en la sucursal que lo subió.
- Opciones: **A)** es de la entidad: se ve en todas las sucursales de la empresa; **B)** es de la sucursal, como hoy, y se escribe así.
- Recomendación: **A**, programado antes de la segunda sucursal (V1).
- Bloquea: V1; en una sola sucursal no hay efecto.

**N-12. Bases de prueba en el MySQL compartido** (CHECKPOINT, 6:45 p.m.).
- Qué pasa: quedaron cientos de bases `pl_*` de corridas cortadas; el MySQL de pruebas se quedó sin memoria. No es de negocio, pero borrar datos pide su visto bueno.
- Opciones: **A)** borrar las `pl_*` cuando no haya pruebas en curso; **B)** solo reiniciarlo.
- Recomendación: **A**.
- Bloquea: la velocidad de las pruebas de integración.

## 3. Documentos por aprobar

**N-13. Lista C2: rutas de lectura con un módulo apagado** (`docs/borradores/rutas-lectura-modulo-apagado.md`, IT-218).
- Qué pasa: decide qué consultas siguen disponibles cuando un módulo se apaga: 84 sí, 58 no, con P1 a P9.
- Opciones: **A)** aprobar tal cual (texto de su §7); **B)** cambiar alguna de P1 a P9.
- Recomendación: **A**.
- Bloquea: el plan de C2.

**N-14. Borrador OC-33: tipo «concepto» en el catálogo** (`docs/borradores/oc-33-concepto-de-catalogo.md`).
- Qué pasa: permite vender cosas que no son producto (flete, cargo por diagnóstico) sin existencias. Lo necesita el taller.
- Opciones: **A)** aprobar el contrato; se programa cuando el plan del taller lo indique; **B)** dejarlo para después.
- Recomendación: **A**. No levanta DEC-182.
- Bloquea: el taller (SPEC-TAL-002 y 004).

**N-15. Levantar DEC-182 (programar el taller)** (`docs/borradores/plan-taller.md`, paso 1).
- Qué pasa: el taller está documentado (D4 a D22 aceptados, DEC-209), pero no se programa mientras siga DEC-182.
- Opciones: **A)** levantarlo y seguir el plan del taller; **B)** esperar a cerrar E1.
- Recomendación: decisión de calendario del dueño; sin recomendación técnica.
- Bloquea: todo el taller (E2).

## 4. Siguen abiertos de antes (solo recordatorio)

- **D-08.** Fecha de la prueba de impresora, lector y cajón en la PC con Windows (`docs/hoja-de-decisiones-2026-12-04.md`).
- **V3.** Leyenda del vehículo en el PDF de la cotización: la redacta el negocio (SPEC-VEN-002 §14).
- **Motivos de reversa** de los saldos iniciales de cartera (SPEC-FIN-001 §14, aprobada sin ellos por DEC-207).
- **SPEC-FIS-002** (adaptador de timbrado): borrador con preguntas que bloquean en su §12; no está lista para aprobar.
- Secciones 2 y 3 de la hoja anterior: las contesta el contador o el cliente, no el dueño.

## 5. Texto para copiar

Marque la opción de cada punto o quite los que no acepte.

```text
Decido sobre la hoja de decisiones del 2026-12-04 (noche): N-01 A, N-02 A, N-03 A, N-04 B, N-05 A, N-06 A, N-07 A, N-08 A, N-09 A, N-10 A, N-11 A, N-12 A, N-13 A, N-14 A. Regístralo como decisión. No acepto con esto ningún otro punto, no levanto DEC-182 ni apruebo SPEC-FIS-002.
```
