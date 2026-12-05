# IT-259 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA, condicionado a la CI** (Linux y Windows). Revisado hasta `241e9fde`, solo los commits de IT-259 (`4623f248`, `739467b5`, unión `0ff8def3` sin resoluciones propias en el código, `241e9fde`). Lectura: sin compilar ni probar (servidor cargado).

## Comprobado por lectura
- Reserva: todos los archivos están en la ficha; `catalogo-api.md` solo cambia lo de COM.
- C-02: tope en `ReglasDeCompra.cs:25`, aplicado en `Recepciones.cs:182` con la compra bloqueada; también cubre la recepción inmediata. La autorización queda ligada a la recepción, el importe y la huella (dañadas, previas y almacén de dañados). Sumas con empresa y sucursal de la sesión.
- C-04: las cuatro consultas con `Seleccion` pasan `@suc` de la sesión (`ProductosProveedor.cs:86, 94, 231, 239`); no hay otra salida de `ultimoCosto`.
- Pruebas: por lectura, `DanadosYUltimoCostoPruebas` detectaría las cuatro mutaciones de la ficha; los diez casos unitarios revisados son coherentes con la regla.

## Interpretaciones «A confirmar»
1. Tolerancia también con dañadas: **confirmar**. C-02 pide «la misma autorización que el exceso», y esa solo se exige sobre la tolerancia. Las dañadas acumuladas quedan topadas en lo comprado más la tolerancia.
2. `exceso` incluye el sobrante por dañadas: **confirmar**. Es el valor que se autoriza y queda en línea, evento y bitácora (BR-CORE-004); no hay en el servidor otro cálculo que lo consuma.
3. Cuentan las dañadas anotadas con `soloDiferencia`: **aceptable** (literal de C-02 y conservadora). Costo: tras cambiar el parámetro, una línea puede pedir autorizar piezas que nunca entraron a inventario (1000 anotadas y 1 nueva en compra de 10: pide 991). Si no se quiere, contar solo filas con `movimiento_danados_id`.

## Menores (no bloquean)
- `DanadosYUltimoCostoPruebas.cs:89`: «otra cantidad» cambia también el exceso; quitar de la huella el almacén de dañados o las dañadas previas probablemente sobreviviría (`Recepciones.cs:195`).
- `compra-detalle.ts:547`: el aviso previo no cuenta dañadas (fuera de la reserva; declarado).
- Título «Recibir más de lo comprado» (`Recepciones.cs:201`) también cuando el exceso es solo de dañadas (declarado).

## No verificado
Compilación, formato, arquitectura, unitarias, integración y mutaciones: solo está lo que reporta el programador (integración completa de Compras anterior a la unión con `main`). No hay PR todavía.

Limpieza: sin procesos ni contenedores propios.
