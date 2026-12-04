# BORRADOR de aceptación — segundo del 2026-12-03 (resto de lo integrado ese día)

> **Borrador. No firmado. Nada aquí está aceptado.** Ningún agente marca aceptación ni firma por el cliente. Los resultados son los que reportan las fichas en `docs/iteraciones/`; no se han repetido para este documento. La integración y el número de pull request salen de `docs/estado.md` («Iteraciones cerradas»).

- Fecha del borrador: 2026-12-03.
- Alcance: IT-061, IT-064, IT-065, IT-066, IT-067, IT-068, IT-069, IT-070, IT-071, IT-075, IT-076, IT-077, IT-078, IT-080 e IT-088. IT-057, IT-060 e IT-062 (e IT-063) están en `BORRADOR-ACEPTACION-2026-12-03-IT-057-060-062-063.md`.
- Cliente: refaccionaria de vehículo pesado (su nombre no va en el repositorio).
- Aprobador interno (agente): **pendiente**; las fichas no traen veredicto de aprobador para estas iteraciones.
- Aceptación humana: Ortega [ ] / el representante del cliente [ ] — firma y fecha: **pendientes**.

## Resumen

| Iteración | Qué es | Pantalla que probar | Estado (`docs/estado.md`) |
|---|---|---|---|
| IT-061 | Seguimiento de clientes en pantalla | Sí, con IT-078 | Integrada (PR 66) |
| IT-078 | CRM encendido y su recorrido | Sí | Integrada (PR 79) |
| IT-066 | Efectivo vigente con turnos abiertos | Sí | Integrada (PR 73) |
| IT-069 | Centavos en devoluciones parciales | Sí | Integrada (PR 73) |
| IT-076 | Parámetros con buscador | Sí | Integrada (PR 77) |
| IT-080 | Existencia inicial capturada a mano | Sí | Integrada (PR 80) |
| IT-088 | Importaciones mayores de 1 MB | Sí | Integrada (PR 81) |
| IT-075 | Pendientes de la revisión de IT-064 | No | Integrada (PR 81) |
| IT-064 | Facturación: configuración en el servidor | No | Integrada (PR 67) |
| IT-068 | Facturación: pantallas de configuración, parte 1 | No: sin ruta ni menú | Integrada (PR 74) |
| IT-067 | Facturación: contratos neutros en Ventas y Caja | No | Integrada (PR 72) |
| IT-065 | Interbloqueo en la carga automotriz | No | Integrada (PR 71) |
| IT-070 | Índice de cotizaciones | No | Integrada (PR 73) |
| IT-071 | Dos huecos de pruebas | No | Integrada (PR 73) |
| IT-077 | Guiones de control del equipo | No (herramientas) | Integrada (PR 78) |

La facturación **no se prueba en pantalla**: la conexión (rutas, menú y bandera) es IT-073, que no figura como integrada, y la bandera `fis` sigue apagada. Sin PAC no se timbra nada.

## Demo (guion, 30 min máximo)

Con datos ficticios.

**Seguimiento de clientes, IT-061 e IT-078 (unos 12 min)**
1. Como vendedor, abrir «Seguimiento». Crear una tarea con «Nueva tarea» y verla en «Mis tareas» y en «Mis pendientes» del inicio, con el contador del menú.
2. En la ficha de un cliente, pestaña «Seguimiento», registrar una interacción. Desde una cotización, usar «Registrar seguimiento».
3. A 1280×720, en «Seguimiento > Cotizaciones», pulsar «Abrir cotización» con el ratón. El rótulo «Seguimiento» del riel debe verse en dos renglones sin partirse mal.
4. Como supervisor o dirección, revisar «Equipo» e «Indicadores». Sin permiso de registrar actividad no debe salir el selector de responsable ni un aviso de «sin permiso».
5. Cortar la red al guardar y reintentar: no debe duplicarse. Corregir una tarea que otra persona cambió: no debe revertirse el cambio ajeno.

**Efectivo con turnos abiertos, IT-066 (unos 3 min)**
6. Con un turno de caja abierto, en «Administración > Catálogos > Formas de pago», intentar cambiar el tipo de la forma en efectivo vigente, o crear una de efectivo con clave menor. Debe rechazarse con mensaje claro.
7. Cerrar los turnos y repetir: debe permitirse.

**Devolución con centavos, IT-069 (unos 4 min; requiere precios de cuatro decimales)**
8. Vender con IVA desglosado 5 piezas de 0.0464 y 1 de 0.0116 (total 0.24) y devolver todo junto. La devolución debe registrarse por 0.24, sin error. No consta en la ficha una prueba en pantalla: si no se pueden capturar esos precios, queda cubierto solo por pruebas del servidor.

**Parámetros, IT-076 (unos 2 min)**
9. En «Administración > Parámetros», buscar por código o descripción, combinado con el filtro de módulo. Probar Alt+B, Enter con una sola coincidencia y Escape.

**Existencia inicial, IT-080 (unos 5 min)**
10. En «Existencias > Existencia inicial», sección «Capturar a mano»: capturar dos o tres productos, simular y aplicar. Editar una línea después de simular debe obligar a simular de nuevo.
11. Salir de la pantalla con líneas capturadas: debe preguntar.

**Importaciones grandes, IT-088 (unos 4 min)**
12. En «Catálogo > Importación», cargar un archivo ficticio de más de 1 MB (por ejemplo, 1.3 MB). Antes respondía 413; ahora debe aceptarse. La apertura admite hasta 2 MB, las importaciones 5 MB y el paquete automotriz 16 MB.

## Qué consta en las fichas

### IT-061 e IT-078 — Seguimiento
- IT-061: parte 1 con 50 pruebas y las dos mutaciones muertas. Revisión ciclo 1 **rechazada** sobre `040ad5f4`; corregidos los seis puntos. Tras unir IT-057, `npm run verificar` en verde (aplicación 2050, herramientas 1196, paquete inicial 495.96 kB, margen de 4 kB).
- IT-078: `crm` encendida; defectos del recorrido corregidos. `npm run verificar` en verde (aplicación 2054, herramientas 1196, 495.96 kB). Tras corregir el ciclo 1: venta, compras, cotizaciones, automotriz, devoluciones y crm 272 de 272; menús y crm 782 de 782; reportes y crm 237 de 237.
- No consta: veredicto del ciclo 2 de revisión de ninguna de las dos; el recorrido `tienda` no se corrió con `crm`; CI final.

### IT-066 — Efectivo vigente
- Release y formato; arquitectura 346 de 346; integración de Caja y catálogos 34 de 34; `catalogos.spec.ts` 10 de 10; las tres mutaciones mueren.
- No consta: revisión ni CI en la ficha.

### IT-069 — Centavos en devoluciones
- Reproducido y corregido según DEC-179, con migración `ven/0008`. Unitarias de Ventas 97 de 97; arquitectura 346; integración 41 de 41 y 12 de 12; la mutación muere.
- Revisión ciclo 1 (Opus): pasa por lectura, con la condición de retirar un LEEME fuera de reserva; el revisor no compiló.
- No consta: corrida con Testcontainers y CI.

### IT-076 — Parámetros con buscador
- Pruebas de administración 185; lint, formato, compilación (inicial 479.28 kB). Clasificada simple.

### IT-080 — Existencia inicial
- Pruebas de inventarios 172 de 172; lint, compilación (495.96 kB) y formato; dos mutaciones muertas. La ficha anota correcciones de revisión.
- **Fuera de lo entregado:** la plantilla descargable del paquete automotriz (el servidor no la entrega y SPEC-AUT-001 no la define).
- No consta: veredicto de revisión, recorrido contra el servidor real, CI.

### IT-088 e IT-075 — Importaciones y catálogos fiscales
- IT-088: reproducido el 413; integración filtrada 75 de 75; arquitectura 346; mutaciones muertas, incluida la de `--reactivar`. Revisión ciclo 1: pasa por lectura, con cuatro menores.
- IT-075: arquitectura 346; unitarias de Fiscal 198; integración filtrada en verde; carga real del catálogo público de 151,001 filas en 4.8 s. Revisión ciclo 1: pasa por lectura.
- No consta: CI en las fichas (las dos revisiones la exigen).

### IT-064 — Configuración fiscal (servidor)
- Arquitectura 346; unitarias con filtro de Fiscal 196; integración de Fiscal 16 de 16; mutaciones 13 y 14 muertas según el relevo.
- No consta: Windows e instalador (la ficha los deja a la CI), veredicto de revisión en la ficha. Los paquetes de la CI van sin catálogos reales.
- Por revisar: la numeración de `c_TasaOCuota` en el orden del archivo.

### IT-068 — Pantallas de configuración fiscal, parte 1
- 19 pruebas filtradas; lint y formato; dos mutaciones muertas. Revisión ciclo 1: pasa, condicionada a la CI, con cuatro menores en corrección.
- No consta: cierre de esos menores ni CI.

### IT-067 — Contratos neutros
- Arquitectura 346; integración filtrada 5 de 5; seis de seis mutaciones muertas. Revisión ciclo 1: falló solo por dos LEEME fuera de reserva; el coordinador la amplió.
- No consta: segundo veredicto ni CI en la ficha. Sin medida de volumen de la consulta por fecha local.

### IT-065 — Interbloqueo automotriz
- Causa explicada y corregida; 40 de 40 repeticiones en GitHub; la mutación muere 3 de 3. Revisión por lectura: pasa, condicionada a la CI.

### IT-070 — Índice de cotizaciones
- Medido con 200,000 cotizaciones: con historial de dos años, convertidas del mes de 638 a 1.9 ms; con todo el historial en 30 días, sin cambio en el mes. Arquitectura 346; volumen 2 de 2 en local (no corre en la CI). Ciclo 2 de revisión: pasa.

### IT-071 — Dos huecos de pruebas
- La ficha solo trae alcance y reserva: **no consta reporte, resultado ni revisión.**

### IT-077 — Guiones de control
- Tres guiones de solo lectura, con salidas de pasa y no pasa en la ficha y `bash -n`. No es parte del producto.

## Evidencias

- Pull requests según `docs/estado.md`: 66 (IT-061), 67 (IT-064), 71 (IT-065), 72 (IT-067), 73 (IT-066, 069, 070, 071), 74 (IT-068), 77 (IT-076), 78 (IT-077), 79 (IT-078), 80 (IT-080), 81 (IT-088 e IT-075).
- Capturas o video: no constan en las fichas.

## Pendientes registrados (no se aceptan como hechos)

- Confirmar en cada pull request la CI en Ubuntu, Windows e instalador: salvo la corrida de repeticiones de IT-065, las fichas no registran su resultado final.
- IT-061 e IT-078: veredicto del ciclo 2; recorrido `tienda`; margen de 4 kB en el paquete inicial.
- IT-064, IT-068, IT-075 e IT-088: conectar las pantallas (IT-073); precisiones en `docs/precisiones-pendientes-2026-12-03.md`; documentar `--reactivar`.
- IT-066: LEEME de Caja y Core.
- IT-067: índice `ven` por fecha local y su medida.
- IT-069: prueba concurrente cerca del tope; devolución de 0.00 a crédito, con saldo a favor y con caja; pregunta al contador sobre la nota de crédito en 0.00.
- IT-071: completar la ficha.
- IT-080: plantilla automotriz, que necesita contrato aprobado.

## Lo que activa esta aceptación

- [ ] Pago de fase contra aceptación, según propuesta (los montos están fuera del repositorio).
- [ ] Inicio de la siguiente fase / piloto de 2 semanas en mostrador.

*Ortega decide la aceptación después de probar en su PC lo que tiene pantalla. Ningún agente firma.*
