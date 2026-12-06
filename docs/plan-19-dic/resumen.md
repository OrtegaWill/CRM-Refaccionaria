# Terminar el 19 de diciembre: veredicto

Corte 2026-12-06, 11:10 a.m., `main` en `22ecb989`. Detalle, fuentes y calendario: `docs/plan-19-dic/plan.md`.
Lo estimado va marcado «(est.)». Solo propone: no acepta nada.

## Veredicto

| «100 %» | ¿Al 19 dic? | Por qué |
|---|---|---|
| **Construido y verificado** (código, CI Linux y Windows, revisión, acta interna) | **Sí con recorte; todo hasta V2 solo en el escenario optimista** | ≈ 140-160 iteraciones pendientes (est.) a 14-17 por día con 4-5 programadores (est.) = 9-11 días, más esperas de especificaciones (plan §2 y §4) |
| **Aceptado** (Ortega y el cliente) | Parcial | Ortega puede aceptar E1 sin factura real y E2 si agenda las demos; la firma del cliente depende de su agenda. Hoy hay 0 módulos aceptados |
| **Operado** (dos semanas con equipo real) | **No** | Para acabar el 19 tenía que empezar el 5; faltan datos reales, equipo real y factura real (roadmap:74) |

**Fiscal real no tiene fecha:** CE-13 sigue bloqueando y SPEC-FIS-002 está en borrador. Sin respuestas del
proveedor no se programa ni se inventa nada; E1 se acepta en dos partes (roadmap:141).

## Fechas por bloque (construido y verificado; optimista / probable / pesimista, est.)

| E1 sin factura | E2 taller | V1-a sincronización | V1-b compras y por pagar | V1-c CRM y consolidado | V1-d traspasos y taller avanzado | V2 |
|---|---|---|---|---|---|---|
| 7 / 8 / 10 dic | 12 / 14 / 17 dic | 12 / 14 / 17 dic | 12 / 15 / 18 dic | 15 / 18 / 22 dic | 17 / 21 / 28 dic | 19 / 23 dic / enero |

**Fecha realista del proyecto completo construido: 22 a 24 de diciembre** (est.). Con el recorte de la
decisión 2: **16 a 17 de diciembre** para E1, E2, V1-a, V1-b y traspasos (est.).

Ritmo medido: 44, 59 y 82 PR integrados el 3, 4 y 5 dic; 1.4 h de mediana del primer commit a `main`;
24 % de revisiones fallan en el ciclo 1; CI del servidor 28 min de mediana (plan §1).

## Cinco decisiones que se piden a Ortega

1. **Delegación hasta el 19 dic y trabajo nocturno.** DEC-233 vence hoy a las 11:50. Misma lista de
   exclusiones (fiscal, datos reales, firmas, pagos, borrados, permisos). Ahorro: 3-4 días (est.).
   > Extiendo la delegación de DEC-233 hasta el 19 de diciembre de 2026 a las 11:59 p.m., con las mismas exclusiones, y autorizo que los agentes trabajen de noche. Regístralo como decisión. No acepto con esto ningún otro punto.
2. **Alcance del 19.** Recomendación: V2, V1-c y el taller avanzado pasan a una segunda entrega; el cliente no
   pierde nada de sus fases comerciales (roadmap:123-134). Ahorro: 5-7 días (est.).
   > Para el 19 de diciembre el alcance es E1, E2, V1-a, V1-b y traspasos con existencia en red; V2, V1-c y el taller avanzado pasan a una segunda entrega. Regístralo como decisión. No acepto con esto ningún otro punto.
3. **Especificaciones de V1 y V2.** Aceptar las 25 dudas de V1-b con sus recomendaciones (texto en
   `docs/propuestas/v1b/dudas-negocio.md:160`) y que agentes de documentos redacten V1-c, V1-d, V2 y
   ADR-015 para aprobarlas tú en dos lotes (9 y 11 dic). Lo de negocio no se aprueba por delegación.
   > Autorizo que agentes de documentos redacten SPEC-CRM-002, SPEC-REP-002, avisos, V1-d, V2 y ADR-015 como borradores, que aprobaré en lotes el 9 y el 11 de diciembre. Regístralo como decisión. No acepto con esto ningún otro punto.
4. **Capacidad.** Cinco programadores (el quinto solo pantallas), hasta tres agentes de documentos y fichas de
   dos pasos en la fila del taller; una sola integración .NET local, salvo una prueba medida de 2 horas con dos.
   > Apruebo cinco programadores, el quinto solo en pantallas, hasta tres agentes de documentos y una prueba medida de dos horas con dos integraciones .NET locales; si falla una conexión del MySQL de pruebas se vuelve a una. Regístralo como decisión. No acepto con esto ningún otro punto.
5. **Bloqueos externos con fecha.** Respuestas del proveedor (CE-3, 4, 5, 8, 10, 11, 13) y del contador antes
   del 9 dic; fecha de prueba con equipo real; fecha de demo con el cliente; datos reales fuera del repositorio.
   > Pediré al proveedor y al contador sus respuestas antes del 9 de diciembre y fijaré con el cliente la fecha de la demo y de la prueba con equipo real. Si no llegan, E1 se acepta en dos partes. Regístralo como decisión. No acepto con esto ningún otro punto.
