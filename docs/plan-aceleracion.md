# Plan de aceleración (2026-12-06)

Análisis: 63 PR fusionados del 5-dic 8:00 al 6-dic 21:15 (unos 50 de cierre de Ola 1, 13 de funcionalidad V1-b y taller).
Pérdidas medidas: CI de 40 a 90 min por PR de backend; 5 CI rojas y 3 revisiones fallidas por contadores;
revisión Opus en serie (unos 40 min); laguna de 7 h esperando decisiones (3:30 a 10:30 del 6-dic); relevos de
programador; servidor saturado (carga 10-12, MySQL 3 GB).

| # | Acción | Estado |
|---|---|---|
| 1 | CI por módulo, compilación única, contadores primero, cancelar corridas (DEC-242, IT-413, PR 254) | En CI |
| 2 | Subir a CI en cuanto el programador entrega; la revisión corre en paralelo; los arreglos son commits nuevos | Aplicado |
| 3 | `antes-de-subir.sh` corre local los contadores filtrados (incluye las clases de Core que cuentan permisos) | Pendiente (tras PR 254) |
| 4 | Dos iteraciones con ficha lista por carril; los programadores escriben su ficha | Aplicado |
| 5 | Una revisión por iteración: Opus en dinero, permisos y seguridad; el ciclo 2 lo verifica el coordinador | Aplicado |
| 6 | Iteraciones más grandes por programador, menos relevos | Aplicado |
| 7 | Tope de 4 programadores de servidor en paralelo; pantallas no cuentan | Aplicado |
| 8 | Una sola propuesta de decisiones para Ortega (`docs/propuestas/decisiones-para-ortega.md`) y delegación nocturna | Pendiente de Ortega |
| 9 | Cada módulo declara sus propias series para que su PR no corra todo (hallazgo de IT-413) | Después de la primera corrida |

Cola de iteraciones: V1-b (F3, C4, PC2 en curso; PF2, PC3, F4, S0, X1), V1-a (SYN-02 en curso; SYN-03 a SYN-09),
V1-c (TR1 en curso; AV1, CR1 y siguientes), V1-d (IN1 en adelante).
