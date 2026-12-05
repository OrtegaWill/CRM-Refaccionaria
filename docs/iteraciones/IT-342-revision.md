# IT-342 — Revisión (dinero, DEC-170; cubre la acotada)

- **Revisado:** `b9124737`, en copia propia actualizada con `main` (`640e722f`, sin conflictos). Fecha 2026-12-05.
- **Veredicto: FALLA** (ciclo 1 de 2).

| # | Comprobación | Resultado |
|---|---|---|
| 1 | Exclusividad: `CalcularPrecios.cs`, `CotizacionListaUnicaPruebas.cs` y la ficha | PASA |
| 2 | Criterios (H1): línea nueva con la lista cotizada; 422 por formas mezcladas; por origen | PASA (pruebas escritas antes del cambio, `2fdfb7eb`) |
| 3 | Ventas sin cotización y sin precio convenido: todas las copias salen de una lista, una forma; el 422 no las toca | PASA (lectura, `CalcularPrecios.cs:221-255`) |
| 4 | Cliente cambiado: SPEC-VEN-002 §5.1 ya lo rechaza (`ven.cotizacion.cliente_distinto`) | PASA |
| 5 | Lista cotizada desactivada o sin precio para la línea nueva: 422 `ven.precio.sin_precio` (`CalcularPrecios.cs:214-244`). Es la consecuencia de BR-CAT-007 (una sola lista), pero contradice el texto de SPEC-VEN-002 §5.1:96 («precio vigente de hoy») | Precisión pendiente del coordinador, no falla del código |
| 6 | **Por origen, precio convenido sin precio en la lista** | **FALLA** |
| 7 | Pruebas filtradas (cotizaciones, cálculo y documentos por origen, precios) | PASA: 40/40 en 338 s, rama actualizada con `main` |
| 8 | Compilación Release sin avisos ni errores; sin secretos ni datos reales; sin giro en VEN | PASA |

**Falla (6).** `CalcularPrecios.cs:417`: la copia de una línea con precio convenido sin precio en la lista toma la forma de la **empresa**; el chequeo nuevo (`CalcularPrecios.cs:258-266`) rechaza entonces con 422 `core.datos_invalidos` todo documento por origen cuya lista (la del cliente o la de omisión) tenga la otra forma. SPEC-TAL-002 §6.1 (tabla de formas, «manoObra libre»: concepto del parámetro y `precioConvenido` obligatorio, sin precio de lista) hace de ese caso un flujo normal: el cierre técnico con una refacción y mano de obra libre se bloquea siempre que la lista del cliente no use la forma de la empresa (DEC-116/125 lo permiten). Hoy ningún módulo llama a `ICalculoPorOrigen` fuera de VEN, pero el contrato está especificado. Ninguna prueba cubre el caso. Decisión que falta (el programador la reportó): con qué forma se expresa el precio convenido sin precio en lista (probablemente la de la lista del documento). Al decidirse, corrección y prueba en el mismo archivo reservado.

Limpieza: sin procesos ni contenedores propios (copia temporal borrada; servidores de compilación compartidos no se detuvieron, por instrucción).

## Ciclo 2 (`dc7faf1d`, 2026-12-05) — Veredicto: PASA

Acotado a la falla 6, con la decisión del coordinador: el precio convenido sin precio en lista queda fuera de la comprobación, como en `main`; su forma se decidió aparte (H-47 C, DEC-219) y no se exige aquí.

| # | Comprobación | Resultado |
|---|---|---|
| 1 | Exclusividad: la rama solo cambia `CalcularPrecios.cs`, `CotizacionListaUnicaPruebas.cs` y la ficha (sobre `main`); `main` posterior no toca Ventas | PASA |
| 2 | Por origen, mano de obra convenida sin precio en lista con refacción de la otra forma: se acepta en los dos órdenes (`CotizacionListaUnicaPruebas.cs:118`) | PASA |
| 3 | El 422 sigue para formas de lista o de cotización: lista cotizada que cambió de forma, dos copias firmes distintas, firme contra lista y firme contra firme junto a mano de obra | PASA |
| 4 | Pruebas filtradas (cotizaciones, precios, cálculo y documentos por origen) | PASA 41/41 (271 s) |
| 5 | M1, sin la exclusión del convenido (`CalcularPrecios.cs:262`): muere la prueba de SPEC-TAL-002 | Muere |
| 6 | M2, sin la lista cotizada (`:214`): muere la de la línea nueva con la lista cotizada | Muere |
| 7 | M3, sin el rechazo por forma (`:268`): mueren 3 de 4 | Muere |

Observación para DEC-219, no exigida aquí: el encabezado sigue tomando `preciosConImpuesto` de la primera línea (`CalcularPrecios.cs:374`). Si la mano de obra convenida va primero, el documento toma la forma de la empresa y no la de la lista. La prueba en orden inverso no lo comprueba.

Limpieza: sin procesos ni contenedores propios; copia temporal borrada.
