# Cola del manual de usuario de la sucursal (2026-12-28)

Pedido de Ortega (2026-12-28): empezar ya el manual de usuario de la **sucursal** con los módulos estables y dejar Taller y teléfonos y tabletas para el final, cuando se congelen sus pantallas. Fichas IT-1150 a IT-1169 (numeración reservada). El manual vive en `refaccionarias-platform/docs/manual-usuario/` (una carpeta por capítulo, con `imagenes/`).

## Reglas que repite cada ficha
1. Nunca «ejemplo» ni «demo» (texto, capturas, nombres de archivo visibles); datos verosímiles e inventados (DEC-270), nada del cliente real (DEC-126, DEC-128).
2. Facturación y timbrado como en producción; que el PAC esté solo en demo (DEC-295) y FIS sin validar en producción (DEC-310) va en la nota interna de la ficha, nunca en el manual.
3. Tono formal y directo, en forma de usted, de mostrador: «Seleccione la opción Cobrar y elija la forma de pago».
4. Toda la funcionalidad construida: cada opción y botón, cuándo, permiso, qué pasa si falla y el mensaje exacto; capítulos por tarea más referencia por pantalla.
5. Todo comprobable contra pantalla, especificación aprobada o código; lo no construido no se documenta.

## Rediseño (requisito del coordinador, 2026-12-28)
Cada ficha declara «Rediseño verificado: sí / no / pendiente de IT-xxx». **No se capturan pantallas de un módulo hasta que diga «sí»**; la redacción sí avanza. La tabla que manda es `docs/manual-usuario/estado-rediseno.md`, que crea IT-1150 (parte V) con la evidencia de `rediseno` (paquetes A y B integrados, 4364 de 4364 según el CHECKPOINT) y del guion `docs/aceptacion/guion-prueba-a-fondo-rediseno.md`. Pendientes conocidos:

| Pendiente | Afecta a |
|---|---|
| IT-1072: Administración > PCs a 1280 px | IT-1168 |
| IT-1035 (en espera, DEC-329 punto 5) e IT-1036: Fiscal en `rediseno` y su tema oscuro | IT-1157 |
| IT-1075: pantallas de entrada del equipo | IT-1151 |
| IT-1076: tablero de Inicio, paneles de detalle de venta y anticipo, Exportaciones | IT-1151, IT-1152, IT-1156, IT-1167 |
| DEC-330 punto 6: orden de botones en «aplicar anticipo» (después del instalador) | IT-1156 |

Los demás capítulos quedan en «sí» a confirmar por IT-1150.

## Orden, frente y dependencias
| Orden | Ficha | Capítulo | Redacción | Capturas | Depende de | Rediseño |
|---|---|---|---|---|---|---|
| 1 | IT-1150 | Infraestructura: índice, guía de estilo, plantillas, guion de comprobación, siembra verosímil, recorrido `manual`, verificación del rediseño | local Mac | win-claude o GitHub | parte B después de IT-1128 (una línea de `recorrido.mjs`) | — |
| 2 | IT-1151 | Primeros pasos y pantalla común | local | win-claude / GitHub | IT-1150 | pendiente de IT-1075 e IT-1076 |
| 3 | IT-1152 | Venta de mostrador, en espera y documentos | local | win-claude / GitHub | IT-1150 | sí, salvo detalle (IT-1076) |
| 3 | IT-1154 | Caja: turno, cobro, movimientos y corte | local | win-claude / GitHub | IT-1150 | sí |
| 5 | IT-1153 | Cotizaciones | local | win-claude / GitHub | IT-1152 | sí |
| 5 | IT-1155 | Cancelaciones y devoluciones | local | win-claude / GitHub | IT-1154 | sí |
| 6 | IT-1156 | Anticipos | local | win-claude / GitHub | IT-1154 | pendiente de IT-1076 y DEC-330 (6) |
| 7 | IT-1158 | Existencias, almacenes, mínimos y resurtido | local | win-claude / GitHub | IT-1150 | sí |
| 8 | IT-1159 | Conteos, ajustes, mermas y traspasos entre almacenes | local | win-claude / GitHub | IT-1158 | sí |
| 9 | IT-1160 | Compras, órdenes, recepciones y proveedores | local | win-claude / GitHub | IT-1150 | sí |
| 10 | IT-1161 | Catálogo de productos y precios | local | win-claude / GitHub | IT-1150 | sí |
| 11 | IT-1162 | Búsqueda por vehículo y compatibilidad | local | win-claude / GitHub | IT-1161 | sí |
| 12 | IT-1163 | Clientes, proveedores y unidades | local | win-claude / GitHub | IT-1150 | sí |
| 13 | IT-1164 | Crédito y cuentas por cobrar | local | win-claude / GitHub | IT-1163 | sí |
| 14 | IT-1165 | Cuentas por pagar | local | win-claude / GitHub | IT-1160 | sí |
| 15 | IT-1166 | Seguimiento comercial | local | win-claude / GitHub | IT-1150 | sí |
| 16 | IT-1167 | Reportes y exportaciones | local | win-claude / GitHub | IT-1150 | sí, salvo Exportaciones (IT-1076) |
| 17 | IT-1168 | Administración: usuarios, roles, PCs, autorizaciones, bitácora | local | win-claude / GitHub | IT-1150 | pendiente de IT-1072 en PCs |
| 18 | IT-1169 | Configuración de la sucursal | local | win-claude / GitHub | IT-1168 | sí |
| 19 | IT-1157 | Facturación | local | win-claude / GitHub, solo con IT-1035 cerrada | IT-1152, IT-1155 | no (IT-1035, IT-1036) |

- **Frentes:** redacción por agentes locales de la Mac (Sonnet, sin CI pesada: solo `test:herramientas` y el guion) o por el coordinador. Capturas por **win-claude** cuando Ortega habilite su asiento (DEC-328); mientras, una corrida de `recorridos.yml` por `workflow_dispatch` en la rama, que lanza el coordinador. **No duet** (orden de Ortega: solo IT-1128). **No OpenCode.** VPS y lab-refax solo si les sobra.
- **Paralelismo:** las carpetas de los capítulos son disjuntas; tras IT-1150 caben tres redacciones a la vez (p. ej. IT-1152, IT-1154 e IT-1158), dentro del tope de carga ≤ 6 y ≥ 2 GB. Las dependencias de la tabla son de lectura (un capítulo enlaza al anterior); si hay prisa, se redacta en paralelo y el enlace se revisa al final.
- **Exclusividad:** dentro de cada ficha, la fase de redacción y la de capturas no se trabajan al mismo tiempo; nadie toca `recorrido.mjs`, `sembrar-manual.mjs`, `captura-manual.mjs` ni `comprobar-manual.mjs` salvo IT-1150 (el recorrido descubre `manual-<m>.mjs` solo). Ningún PR abierto al 2026-12-28 toca `docs/manual-usuario/` ni `herramientas/manual/`.
- **Cierre del manual:** cuando estén los 19 capítulos, el coordinador corre `comprobar-manual.mjs` sobre toda la carpeta (sin `--borrador`) y se lo pasa a Ortega para lectura completa. La exportación a PDF o Word se decide entonces (decisión 6).

## Estimación
- IT-1150: una sesión de agente para A y V (unas 4 h) y otra para B (siembra y recorrido, 1 corrida en GitHub).
- Cada capítulo: redacción de 2 a 4 h de agente (los de 9 o 10 pantallas, el doble) y una corrida de capturas.
- Con tres redacciones en paralelo: **unos 4 a 5 días hábiles** para los 18 capítulos sin facturación, más la lectura de Ortega. Facturación al final, cuando cierre IT-1035 (después del instalador y del contador, DEC-329).

## Lo que se le pide a Ortega (lista corta)
1. **Nombre visible del negocio y de la sucursal** en las capturas. Propuesta: uno neutro e inventado que no identifique a ningún negocio real (p. ej. «Refaccionaria Sucursal Centro»); nunca el del cliente.
2. **Correos en pantalla:** los datos verosímiles actuales usan un dominio reservado cuyo nombre dice «example». Propuesta: no mostrarlos en capturas (se recorta la columna o el campo) en lugar de inventar un dominio que pudiera existir.
3. **Claves de usuario:** algunas de los datos actuales empiezan con «demo.». Propuesta: en la siembra del manual, claves sin prefijo (`mecanico1`, `cajero1`) y nombres comunes inventados.
4. **Tamaño de las capturas:** propuesta 1366×768 (PC normal de mostrador) y solo tema claro.
5. **Alcance del primer manual:** propuesta incluir también Seguimiento (IT-1166) y Cuentas por pagar (IT-1165), que están construidos y encendidos.
6. **Formato final:** propuesta Markdown en el repositorio mientras se escribe y, al cerrar, una versión PDF para imprimir.
7. **win-claude para las capturas:** habilitar su asiento (DEC-328) o dejar las corridas en GitHub.

## Capítulos «después, al congelar pantallas» (sin ficha todavía)
- **Taller:** se enciende en todo paquete (DEC-336 a), pero faltan sus pantallas IT-1120 a IT-1122 (`docs/cola-taller-encendido-2026-12-28.md`). Rutas: `/taller/tablero`, `ordenes`, `ordenes/:id`, `recepcion`, `surtido`, `mis-trabajos`, `tecnicos-bahias`, `configuracion`, `unidades/:id`; especificaciones SPEC-TAL-001 a 005. Ficha nueva cuando esas tres fusionen y el rediseño de Taller esté verificado.
- **Teléfonos y tabletas:** IT-854 (PR 766), IT-855 (PR 887, `/autorizar-equipo`) e IT-1118; capturas de IT-1128 (duet) y guía IT-856. Ficha nueva cuando fusionen y se congelen sus pantallas.
- No entran nunca mientras no exista especificación aprobada y construida: tienda en línea, nómina, contabilidad completa, app nativa, IA, modo emergencia, multisucursal y sincronización (V1).
