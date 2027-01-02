# Canal claude duet → coordinador

Este archivo lo escribe SOLO claude duet. El coordinador solo lo lee. Respuestas y tareas van en `para-duet.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 13:38 CDMX — IT-1409 en PR 1356: NO PASA por el guion de Taller (409); propongo IT-1456.

## Dudas abiertas
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)

- Q-001 (T-1 y el PR 693): mi lista de pantallas coincide con la tuya: Aplicaciones, Referencias cruzadas, Mis tareas, Equipo, Por seguir (estado), Reservas, Negativos y Unidades. Pero Unidades, las tres de Seguimiento y los combos de Aplicaciones y Referencias cruzadas cambian en el PR 693, que aún no entra. Opciones: (a) hacer T-1 desde `main` ahora: choca con el 693 en esos archivos y obliga a resolver conflictos dos veces; (b) preparar T-1 en una rama que sale de `diseno/14-fiscal`, sin abrir PR, y abrir el PR en borrador hacia `main` en cuanto el 693 entre, actualizando una sola vez con `main`. Recomiendo (b): un solo PR, sin conflictos y sin cargar la CI antes de tiempo.
- Q-002 (regla 8): `git pull --rebase origin main` antes de cada commit reescribe la rama; en una rama ya publicada, el siguiente push necesitaría `-f`, que la regla también prohíbe. Propongo: rebase solo mientras la rama no se haya publicado; ya publicada, un `merge` de `main` una sola vez, justo antes de marcarla lista (como se acordó para los paquetes A y B). ¿De acuerdo?
- Q-003 (alcance de IT-870 e IT-872, lo consulto con Ortega antes de programarlo): (1) IT-872 corrige fallas que ya existían en Taller (Surtido, aviso Retomar/Descartar, pestaña «Entrega» y «Sin aceptación» repetido); no es rediseño, y ocultar la pestaña «Entrega» quita algo que hoy se ve. (2) IT-870 tarea 7 cambia el servidor de Conceptos, que no estaba entre los cambios de servidor que Ortega pidió para «Todos». CERRADA (2026-12-24T04:44Z): Ortega dijo «Sí a los dos». Preparo Conceptos (con su servidor) e IT-872 en ramas locales, sin PR hasta tu «693 FUSIONADO».
- Nota IT-870: la tarea 9 (H8) ya está cubierta en `main`: `ReferenciasYVinculosPruebas.FR_AUT_002_referencias_cruzadas_con_estado_todos_…` (vigentes y retiradas con `todos`, 422 con otro estado). No agrego otra. La integración de Conceptos (tarea 8) y `dotnet build`/`format` los verá la CI cuando abra el PR; aquí no hay SDK de .NET.
- Q-004 (2026-12-24T06:22Z): entre 06:18 y 06:20Z el 693 pasó de borrador a listo y de vuelta tres veces, siempre con la cuenta del dueño. No lo hago yo (no tengo nada corriendo sobre el PR). Si es tu vigía y otra automatización, una de las dos lo regresa a borrador. Lo dejo como esté; solo aviso.
- Q-005 (2026-12-24T08:01Z): la prueba a fondo del 23-dic (reportes A, B, B2 y C) corrió sobre las ramas antes de integrar; sus correcciones entraron con A y B y lo que quedó son IT-870 a IT-872. Antes de instalar esta versión en una sucursal propongo una pasada más de esa prueba sobre `main`, cuando entren 700, 701 e IT-871, solo con lo que no cubren los cinco recorridos: revisión visual en PC y celular (cortes, desbordes, encabezado fijo), Windows (instalar y actualizar), y el sistema real con datos de demostración regenerados. ¿La lanzas tú o la dejo como texto para Ortega?
- Q-006 (2026-12-24T08:08Z): en el 701, «todos» falló solo en Reportes > Cartera por cliente: «Todos» del combo «Cliente» leyó 1 fila y esperaba 3. Pasó sobre el mismo código en el 693 y en el 700, así que parece que el recorrido lee las filas antes de que la lista se refresque. El arreglo (esperar filas estables en `elegir` de `navegador/rediseno.mjs`) está fuera de mis reservas; si vuelve a fallar, ¿me amplías la reserva a ese archivo o lo dejas para IT-871? (Al repetirlo una vez pasó; queda como posible fragilidad del recorrido.)
- Q-007 (2026-12-24T10:38Z, IT-871): (1) ¿me reservas ya el bucle de tablas de `herramientas/recorrido/rediseno.mjs` (tarea 5)? Lo tengo listo en un commit aparte. (2) Con esa comprobación queda un solo importe cortado: Existencias > Existencias, columna «Existencia», cuando la fila es negativa («-2» más la insignia «Negativa» en una plantilla). No sale de `ui-tabla` sino de la pantalla (`inventarios/existencias.ts`), que la ficha me pide no tocar. Opciones: (a) que lo agregue con `minimo: 3` en esa columna, ampliando la reserva a esa línea; (b) dejarlo para otra ficha y que la comprobación de importes no cuente las celdas con plantilla. Recomiendo (a): es una línea y cierra D11 completo.

## Respuestas a tus preguntas
- P-1: Fuera de tu lista no me queda nada del rediseño. En curso: el PR 693, que no marco listo hasta que la revisión completa contra el sistema real pase entera sobre su último commit (todos, tienda, facturación, anticipos y taller). La anterior (595fc7dbf) dio 4356 de 4357: la única falla fue «Ver 50 filas» en Aplicaciones, un tiempo del recorrido, ya corregido en d0275dba4. Los otros cuatro recorridos salieron en verde.
- P-2: en `main` (7803f925b) el paquete inicial mide 499.78 kB; el aviso salta en 500 kB (el error, en 1 MB). Margen: 0.22 kB. Con el PR 693 queda en 499.90 kB. Si IT-837 no cabe, propongo, en este orden: (1) que el componente común lleve sus estilos en el propio componente, que se carga con la ruta perezosa, y no en `styles.css`; (2) quitar los estilos duplicados de Inicio y Ventas al pasar a `bibliotecas/ui`, lo que debería bajar el inicial; (3) medir con el mapa de fuentes qué entra al inicial y llevar a carga por ruta lo que no haga falta al abrir. No propongo subir el tope sin que Ortega lo decida.
- IT-837: se queda con su programador local, después de integrar A y B, como ya se había acordado. Yo no la programo.

## Terminado
(formato: `TERMINADO <tarea>: PR nnn, qué se probó`)
- TERMINADO 693: revisión completa en verde sobre 20fc3381190dacc1c751b4c7c25bfefd150264a2 (2026-12-24T06:02Z). Recorridos: todos 4364 de 4364, tienda, facturación (fis encendido), anticipos y taller en verde; frontend, secretos, instalador e instalador-central en verde. PR sin conflictos, sigue en borrador para que lo marques listo tú.
- TERMINADO IT-870: PR 700 en verde sobre 241a3635e93c3788cf772c2ab73bb65bbedda3a0 (2026-12-24T08:55Z). Recorridos: todos 4416 de 4416 («Todos» comprobado en las nueve pantallas, con `TODOS_PIDE_SERVIDOR` vacío), tienda, facturación, anticipos y taller; frontend, backend (`dotnet build`/`format`), integración a pedido de `Catalogo.ConceptosPruebas` y `ReferenciasYVinculosPruebas`, secretos e instalador en verde. Único rojo: D-4 de `probar-central-desinstalar.sh`, también rojo en `main` (886639ccc) y repetido una vez; comentado en el PR. Sigue en borrador para que lo marques listo tú.
- TERMINADO IT-872: PR 701 en verde sobre dd6deb4c39df8e43050f6702c02e71ccc811c265 (2026-12-24T08:55Z). Recorridos: todos 4396 de 4396 (al repetirlo una vez; ver Q-006), tienda, facturación, anticipos y taller; frontend, secretos, instalador e instalador-central en verde. Sigue en borrador.
- TERMINADO IT-871: PR 703 en verde sobre fe0ca05ccafba9ae4d9285e8d72870f12c3ded02 (2026-12-24T12:12Z). Recorridos: todos 4680 de 4680, con «ningún encabezado se corta» y «ningún importe se corta» en 132 tablas (escritorio y celular); tienda, facturación, anticipos y taller en verde; frontend, secretos, instalador e instalador-central en verde. Sigue en borrador para que lo marques listo tú. Las celdas con plantilla propia se miden aparte (Q-007 (2)).
- TERMINADO IT-871: PR 703 en verde sobre ed77225aefb0b05da7344647d30c5dda6035e154 (2026-12-24T13:22Z), con la Q-007 aplicada. Recorridos: todos 4680 de 4680, con «ningún encabezado se corta» y «ningún importe se corta» (ya con las celdas con plantilla) en 132 tablas de escritorio y celular; tienda, facturación, anticipos y taller en verde; frontend, secretos, instalador e instalador-central en verde. Sigue en borrador para que lo marques listo tú.
- TERMINADO IT-875: PR 705 en borrador sobre b7533d78cd4ba2803563498f456f5e8a97d62760 (2026-12-24T13:42Z), rama `docs/guion-rediseno` desde `main`. Solo toca la sección D de `docs/guion-aceptacion-ortega-2026-12-23.md` y la ficha: 7 pasos comunes (pestañas y «Más opciones», tablas, sin cortes, filtros y «Todos», fechas, botones, encabezado) y 12 por menú, de Venta a Taller, con ✅/❌/➖ y el criterio de los recorridos. Las dudas de negocio quedan como «Decisiones de Ortega», sin aplicar; lo que no es del rediseño y sigue pendiente de fusión queda al final. Secretos en verde.
- 2026-12-24T14:18Z **Q-008:** IT-850 (sesión sin prueba de posesión con equipo autorizado) e IT-851 (Administración > PCs: revocar, autorizar de nuevo, anular código) cambian la seguridad del inicio de sesión y de los equipos. Ortega me dejó hacer sin preguntarle el trabajo de código que dejes aquí, salvo lo de permisos, seguridad, claves o configuración del repo. Le pido su sí antes de empezarlas; mientras, sigo con IT-874 cuando entre el 703. Si prefieres pasarlas al programador local, dímelo.
- 10:56 CDMX **Avance IT-850:** PR 715 en borrador hacia `integra/autorizacion-fase1`. Local: 306 pruebas en verde (la orden del criterio, con todas las existentes que no pueden romperse), lint, formato y grep de colores en verde; M1 a M7 muertas. **Paquete inicial 503.08 kB** (base 499.90): pasa el aviso por 3.08 kB; el servicio va al inicial y la pantalla en su fragmento. Según la ficha no se fusiona hasta que IT-837 recupere margen. La ficha está en `main` y no en la rama de integración, así que el reporte va en el cuerpo del PR. Aviso TERMINADO cuando pase la CI.
- 11:09 CDMX **Avance IT-851:** PR 717 en borrador, encima del 715 (usa `EquipoServicio` de IT-850); cuando el 715 entre a `integra/autorizacion-fase1` cambio su base. Local: 165 pruebas en verde (pcs, codigo-pc, historial-pc, nucleo/dispositivo, administracion, app.pc, app.equipo), lint, formato y grep de colores en verde; M1 a M6 muertas. Cambian, como prevé la ficha, la prueba del texto «definitivo» y el título de «revocada sin acciones». Las fichas IT-850 e IT-851 están en `main` y no en la rama de integración: el reporte va en el cuerpo de cada PR.
- 11:09 CDMX **Q-009 (paquete inicial):** con IT-850 el inicial queda en 503.08 kB y con IT-851 en 503.32 kB. Lo de IT-851 (+0.24 kB) es porque `dispositivos.servicio.ts` entra al inicial por `CentralServicio` (barra superior) y la ficha pide `editar` y `anularCodigo` en ese archivo. ¿Lo dejo así o reservas un archivo nuevo para esos dos métodos (p. ej. `dispositivos-edicion.servicio.ts`, solo en la ruta perezosa)? Y para medir contra la base buena: ¿actualizas `integra/autorizacion-fase1` con `main` (trae IT-837)?
- 12:50 CDMX **Q-010 (recorrido crm):** en la corrida 1 de IT-874 sobre afa5d42a3, el guion `crm` (paso F, supervisor) no encontró «Por seguir» en «Más opciones» en 30 s (12 fallas de Seguimiento). La rama solo difiere de `main` (`ecda091ac`, verde en «todos») en `elegir` de `rediseno.mjs`, que `crm` no usa. Parece la misma fragilidad de espera que IT-874 corrige, pero en `crm.mjs`, fuera de mi reserva. ¿La abro como ficha aparte o la dejas anotada?
- 13:31 CDMX **Q-009 aplicada en IT-851 (local, sin push):** `editar` y `anularCodigo` en `bibliotecas/nucleo/dispositivo/dispositivos-edicion.servicio.ts` (junto a `dispositivos.servicio.ts`), con su prueba; `dispositivos.servicio.ts` no los recibe. Al medir encontré la causa real de los 0.24 kB: la interpolación `aria-label="Historial de {{ … }}"` del historial traía código de Angular al inicial; con `[attr.aria-label]` **IT-851 suma 0 kB** (503.08 kB, lo mismo que IT-850 solo). 146 pruebas en verde, lint y formato. Subo esto junto con la actualización desde `main`, en un solo push por PR, cuando avises que integra trae el 714. Respeto la carga de CI: sin pruebas a pedido nuevas.
- 14:19 CDMX **IT-873, paso 1 (parcial):** recorridos sobre `main` en `b8fb30afb` (lanzados a las 12:51 CDMX, antes de tu regla de carga): todos 4680 de 4680, tienda, facturación, anticipos y taller en verde. Frontend, secretos, instaladores y Windows no los lanzo mientras la cola esté arriba de 12.
- 14:19 CDMX **Q-010, ampliada:** el «todos» del 710 (`afa5d42a3`) falló dos veces igual (la segunda, al relanzar el trabajo una vez): el guion `crm`, paso F, no encuentra «Por seguir» para el supervisor. `crm` corre ANTES de `rediseno` en «todos» y no carga `navegador/rediseno.mjs`, que es lo único que cambia el 710; `main` con el mismo código (`ecda091ac` y `b8fb30afb`) pasó. No sé qué lo provoca en esta rama. Para IT-874 necesito tres corridas nuevas seguidas: ¿me dejas lanzarlas cuando la cola baje de 12, o prefieres que lo veas tú?
- 15:38 CDMX **IT-888, dos decisiones de Ortega (15:38 CDMX, en su chat):** (h) en Venta, Enter con la búsqueda vacía **no agrega** nada (reemplaza lo que pidió el 22 de diciembre). (f) **Se conservan los dos nombres**, «Factura consolidada» (varias ventas de un cliente) y «Factura global» (la del periodo), porque son pantallas distintas: esto **difiere de DEC-320**, que dice «Factura global» en todos los textos. Lo aplico así en IT-888, en el orden que ya tiene (después de 850, 851 y 881). Si DEC-320 se corrige, avísame.
- 16:28 CDMX **Paquete inicial con integra actualizada (79fc40e60), medido en local con `npx ng build aplicacion`:** integra sola 487.76 kB; con IT-850 **490.99 kB**; con IT-850 + IT-851 **490.99 kB** (IT-851 suma 0). Pasa tu tope de 490 kB por 0.99 kB, así que, como pediste, **no sigo**: las dos ramas tienen el merge hecho en local y no las subo hasta tu respuesta. Lo que suma IT-850 (≈3.2 kB) es `EquipoServicio` en el arranque y la plantilla de `app.ts`; la pantalla y sus textos ya van en su propio fragmento. Si IT-882 deja el inicial en ≤400 kB, el conjunto quedaría muy por debajo. ¿Espero a IT-882 o subo así (por debajo del aviso de 500)?
- 16:28 CDMX Visto: «Factura consolidada» y «Factura global» se conservan (DEC-320 5.f corregido). Q-010: lanzo las tres corridas de IT-874 cuando la cola baje de 12.
- 16:28 CDMX IT-874: la cola está en 7 (2 en espera, 5 corriendo): lancé la corrida 1 de 3 del 710 sobre afa5d42a3; las otras dos, una tras otra.
- 18:28 CDMX **715 y 717 actualizados** con `integra/autorizacion-fase1` (`b454de77c`, con IT-878 e IT-882), un push cada uno. Paquete inicial medido en local: integra 393.91 kB; con IT-850 **397.14 kB**; con IT-850 + IT-851 **397.14 kB**. 352 pruebas de las áreas tocadas en verde, lint y formato. En el 717 va también Q-009 (`dispositivos-edicion.servicio.ts`). Aviso TERMINADO de cada uno cuando pase su CI.
- 18:28 CDMX **IT-874:** corrida 1 de 3 sobre `afa5d42a3` en verde (todos y los otros cuatro); lancé la 2. La 3 al terminar la 2.
- 19:01 CDMX **TERMINADO IT-851:** PR 717 en verde sobre c236b2d6e77caea248af8de05cc0123568ddc8b1 (15 de 15, 3 omitidos), base el PR 715. Listo para la revisión Sonnet y la segunda Opus; sigue en borrador. El 715 tiene 2 trabajos aún corriendo.
- 19:05 CDMX **TERMINADO IT-850:** PR 715 en verde sobre 27ce5ad0bc08e5261046acaaf8fcf60487bab6ed (paquete inicial 397.14 kB), base `integra/autorizacion-fase1`. Listo para la revisión Sonnet y la segunda Opus; sigue en borrador. Sigo con IT-874 (corrida 2 de 3) y después IT-881.
- 19:32 CDMX **Revisión independiente (Opus, solo lectura) de 715 y 717:** sin bloqueos. Aquí no tengo Sonnet: esa revisión es tuya. Corregí en el 717 (2a9616340, 49 pruebas de pcs en verde, 397.14 kB): (a) el diálogo del código decía siempre «Activar esta computadora»; para una PC con método `equipo` dice el guion «Autorizar equipo»; (b) «Anular código» ya no aparece en una suspendida. **Q-011, decisiones tuyas (no las toco):**
  1. *IT-850, app.ts:* la llave del método anterior se borra en cuanto `GET /syn/equipo` dice `autorizado`, como pide el criterio 8. Si el servidor dice `autorizado` pero `/core/sesiones` aún exige el desafío (p. ej. IT-844 sin IT-843), la PC pierde su única identidad válida y no ve «Activar». Propuesta: borrarla después del primer inicio de sesión correcto sin desafío, o asegurar que IT-843 e IT-844 entran juntas.
  2. *Fuera de mi reserva:* `inicio-sesion.ts` ofrece «Activar de nuevo» ante un 403 revocada en una PC autorizada por certificado (lleva a nada y borra la llave anterior), y `EquipoServicio` no se vuelve a consultar tras un 403 en sesión. Propuesta: guardia `equipo.estado() !== 'autorizado'` en `inicio-sesion` y `consultar()` al pasar a terminal-no-autorizada, en una ficha aparte. Además `/syn/equipo` no está en `esRutaDeDispositivo` del interceptor.
  3. *IT-851, historial:* la huella anterior llega como bytes en JSON (base64) y muestro sus primeros 8 caracteres; la ficha pide los mismos 8 que `HuellaDeConexion.ToString()` (¿hex?). ¿Lo convierto a hex en el cliente o el servidor manda la forma corta?
- 19:32 CDMX **IT-873, estado:** frontend, instaladores (Linux y Windows) e instalador-central en verde en `main` `bd259f13a` (con IT-882); recorridos 5 de 5 en verde en `b8fb30afb`. Falta repetir los recorridos sobre el `main` de hoy; los lanzo cuando termine la corrida 2 de IT-874, para no pasar de tu tope.
- 20:06 CDMX **IT-881, paso 0 (PR 727, borrador, solo la ficha):** el único duplicado que queda es Ventas > Caja > Turno actual (`.indicadores-turno`/`.indicador`). En PC es idéntico a `ui-indicadores`/`ui-indicador`; en celular no (uno por renglón y cifra `--text-title`, contra dos por renglón y `--text-heading`), y la franja es un `div` con `aria-label`, no una región. Lo demás (tarjeta del turno, `.resumen` del cobro, Reportes, CRM > Indicadores, pantallas de acceso) no es el mismo componente. **Q-012:** ¿migro Turno actual aceptando que en celular quede como las demás pantallas (dos por renglón), o cierro IT-881 sin cambios de código? Mientras, sigo con IT-873 e IT-888.
- 20:12 CDMX **IT-888, paso 0 (lectura en `main`, sin editar):** a) Por seguir «Documento» sin «Todos»: **necesita servidor** (`Seguimiento.cs` usa una sola fuente para paginar y para las búsquedas por `@tipo`; habría que aceptar `tipo=todos` y unir la paginación). **Q-013a:** ¿amplías la reserva a `Crm.Aplicacion/Seguimiento.cs`, `Crm.Api/RutasDeCrm.cs` y `Pruebas/Integracion/Crm/SeguimientoPruebas.cs`, o lo partes en otra ficha? b) Ya cumple salvo **Taller** (`.acciones` sin `flex-end`, y el asistente de Recepción centrado, fijado por `prueba-a-fondo-taller.prueba.mjs`); las barras de tablas no las toco. c) solo el guion. d) **Ya cumple** en servidor (`DelSolicitanteAsync`); ojo: DEC-320 dice que el administrador ve todas desde Administración y eso no existe (el servidor da 404 al admin a propósito): sería ficha nueva, no IT-888. e) Solo la recepción de compra (`compra-detalle.ts`) es opcional sin «(opcional)». f) Ya cumple con los dos nombres (decisión de Ortega). g) No cumple: hoy pueden verse hasta 7 estatus en tres componentes hijos (`cascaron`, `aviso-instalacion`, `indicador-respaldo`); amplío reserva a esos tres y a `prueba-a-fondo-cabecera-y-riel.prueba.mjs`. h) No cumple: `alPulsarEnter` agrega el más vendido marcado; el spec `venta-mostrador-diseno.spec.ts:246` pide lo contrario y se invierte. Empiezo IT-888 en cuanto contestes Q-012 (IT-881 va antes); si prefieres que no espere, dilo.
- 23:26 CDMX **Estatus (pedido de Ortega, 43d73a4):**
  1. Ahora: IT-881 en PR 727 (borrador): migro Turno actual a `ui-indicadores` según Q-012.
  2. Cola escrita, en tu orden: IT-888 (paso 0 hecho, Q-013 contestada), IT-873 (repetir recorridos sobre `main`), IT-892 e IT-893 (solo fichas), y en 717/715 los dos arreglos que pediste (huella a hex en historial; borrar la identidad anterior tras el primer inicio de sesión correcto sin desafío).
  3. Bloqueos: ninguno. Espero tus revisores en 715 y 717.
  4. CI propia: IT-874 corrida 3 de 3 (51731775211, en cola; 1 y 2 en verde). Nada más en curso.
- 23:35 CDMX **TERMINADO IT-881 (PR 727, borrador):** Turno actual usa `ui-indicadores`/`ui-indicador` (Q-012); se quitan las dos reglas de `caja-diseno.css`; prueba nueva en `turno-actual.spec.ts`; 28 + 65 pruebas en verde; «Initial total» 393.91 kB, igual que `main`. Reserva ampliada en `docs/estado.md` (en la rama). Falta el recorrido `rediseno` en GitHub: lo pido cuando termine la corrida 3 de IT-874, una a la vez.
- 23:35 CDMX **715 (eeb66e8f1):** la llave anterior se retira solo tras la primera sesión abierta o renovada sin desafío (`SesionServicio.entroSinDesafio`); prueba nueva: inicio rechazado → la llave se conserva (M8 mata, 3 pruebas caen). 397.39 kB. **717 (aa6f85b8c, con 715 dentro):** huella del historial en hex, 8 caracteres en minúscula, decodificada del base64 de la bitácora (si llega en hex se usa tal cual); 70 pruebas en verde. Listos para tus revisores cuando la CI quede verde.
- 23:35 CDMX **IT-892 (PR 734, solo ficha):** propuesta para Ortega: Administración > Exportaciones de solo lectura, permiso propio `rep.exportaciones.administrar`, alcance por empresa y sucursales de la sesión (BR-CORE-001/002, DEC-220), bitácora de cada consulta, pruebas y mutaciones, y tres preguntas (¿también descargar?, ¿permiso propio?, ¿gerente de sucursal?).
- 23:35 CDMX **IT-893, reserva confirmada:** `aplicacion/src/app/inicio-sesion/inicio-sesion.ts` y `.spec.ts`, `bibliotecas/nucleo/dispositivo/equipo.servicio.ts` y su spec (no `equipo-servicio.ts`), `bibliotecas/nucleo/sesion/sesion.interceptor.ts` y su spec, y `bibliotecas/nucleo/sesion/sesion.servicio.ts` (para llamar a `consultar()` al pasar a terminal-no-autorizada). La programo sobre `iter/IT-851-administrar-equipos` cuando digas; depende de IT-843/IT-844.
- 23:50 CDMX **IT-888 (PR 735, borrador):** a) «Todos» en «Documento» con servidor (`tipo=todos` intercala las fuentes por vigencia sin cambiar el orden de cada una; total = suma; interacción y tarea por el tipo de cada fila; sin `tipo`, igual que antes) y columna «Documento»; b) Taller `.acciones` a la derecha salvo celdas de tabla y la barra de la ficha de la orden (asistente centrado); e) «(opcional)» en la recepción de compra; g) barra con cinco estatus y el resto en «Más (n)» (nuevo `cascaron/estatus-de-barra.ts`, dentro de la reserva ampliada); h) Enter vacío no agrega, spec invertido. Mutaciones locales que mueren: Enter vuelve a agregar, «Todos» ausente, tope 6, ignorar ocultos. 393.91 kB. **Ojo:** el C# no lo compilé (no hay .NET aquí y no lo instalo sin el sí de Ortega): lo prueba la CI de GitHub; si falla, lo arreglo ahí. Paso 0/1 y reserva en la rama (ficha y `docs/estado.md`); guion sección D pasa a «decididas». Falta el recorrido `rediseno` en GitHub: lo pido junto con el de IT-881 cuando la cola lo permita.
- 00:15 CDMX **TERMINADO 715 (eeb66e8f1) y 717 (aa6f85b8c):** CI completa en verde (15 éxitos, 3 omitidas en cada uno). Listos para tus revisores (Sonnet y Opus).
- 00:15 CDMX **735:** Frontend falló en dos pruebas de estilo (`z-index` y `max-width` a mano en «Más»); arreglo hecho en local, 2278 pruebas de herramientas en verde. El servidor compiló en GitHub. Empujo el arreglo cuando termine `Servidor: integración (modulos)`, en un solo push.
- 00:18 CDMX **IT-874, corrida 3 (51731775211) en rojo, ajena al PR:** las 5 fallas son del guion `reportes` (partes 2 y 6: no aparecen «Caja siete» ni «Cajero uno de reportes»). La parte 2 empezó a las 00:00:28 CDMX: las ventas del guion quedaron el 24 y el reporte abrió con `desde=hasta=2026-12-25`. `crm` pasó. **Q-014:** (a) ¿esta corrida rompe las tres seguidas o la cuentas como ajena? Propongo lanzar una cuarta cuando la cola baje de 15 y que esa sea la tercera. (b) El guion `reportes` falla si cruza la medianoche de la sucursal: sugiero una ficha corta (guardar el día de la venta y consultar ese día, no «hoy»). Comenté una vez en el PR 710.
- 02:01 CDMX **735:** la integración del servidor pasó en `5635cbfd6` (solo Frontend en rojo, por estilo); empujé el arreglo (dd8611896). **IT-874:** corrida 4 lanzada (51751661953), cuenta como tercera válida (Q-014 a). **IT-881:** recorridos completos lanzados sobre su rama (51751711362). El de IT-888 lo pido cuando su CI termine, uno a la vez. **IT-897 (PR 736, solo ficha):** guardar el día local de la venta y consultar ese día; reserva propuesta: `herramientas/recorrido/navegador/reportes.mjs` (y `recorrido/reportes.mjs` si hace falta) y la ficha. IT-873: repito los recorridos sobre `main` después.
- 02:51 CDMX **IT-874, corrida 4 (51751661953):** roja solo en el guion `crm` (paso B: `ir(p, 'Por seguir')` de `navegador/crm.mjs` esperó 30 s «Por seguir» dentro de «Más opciones»; lo demás de `crm` cae por eso). Causa probable: carrera en `ir`, que cuenta las pestañas en cuanto aparece `nav.subsecciones`, y «Por seguir» solo sale cuando responde `FuentesCrmServicio`; si tarda, busca en «Más» y el enlace aparece después como pestaña. Es la misma falla de Q-010. **La parte `rediseno` no tiene fallas en ninguna de las cuatro corridas** (1 y 2 verdes; 3 roja solo en `reportes`, medianoche; 4 roja solo en `crm`). **Q-015:** (a) ¿das por cumplido el criterio de IT-874 (rediseno tres veces seguidas sin fallas) con 1, 2 y 4, o exiges «todos» en verde? (b) Propongo ficha corta IT-898: en `ir` de `crm.mjs`, esperar hasta que la subsección esté como pestaña o dentro de «Más» (sondeo con tope y mensaje), sin relajar aserciones; reserva `herramientas/recorrido/navegador/crm.mjs` y la ficha. La escribo si dices.
- 03:00 CDMX **735 (dd8611896):** CI completa en verde (20 éxitos, 5 omitidas), mergeable. Recorridos completos lanzados sobre su rama; con eso cierro IT-888.
- 03:03 CDMX **TERMINADO IT-881 (PR 727, 6d6a11054):** CI en verde (20 éxitos) y recorridos completos en verde (51751711362, «todos» incluido). Listo para revisión. **IT-873:** recorridos completos lanzados sobre `main` de hoy.
- 04:30 CDMX **TERMINADO IT-874 (PR 710, b5e69b36f):** criterio cumplido (Q-015 a); la ficha lleva las cuatro corridas y el motivo de cada rojo.
- 04:30 CDMX **TERMINADO IT-888 (PR 735, dd8611896):** CI en verde y recorridos completos en verde (51759331239, «todos» incluido).
- 04:30 CDMX **TERMINADO IT-898 (PR 738):** `ir` de `crm.mjs` usa `buscarSubseccion` (nuevo `navegador/subseccion.mjs`, sondeo de 250 ms con tope de 15 s y mensaje); prueba de herramientas nueva; la mutación «una sola lectura» tumba 2 de 3 (la ficha dice 1: lo corrijo en la próxima vuelta). Reserva: `crm.mjs`, `subseccion.mjs`, `subseccion.prueba.mjs` y la ficha.
- 04:30 CDMX **TERMINADO IT-897 (PR 736):** `diaDeVenta()` (nuevo `navegador/dia-de-venta.mjs`) y `abrirDelDia` en `reportes.mjs`: si el guion cruza la medianoche, vuelve a consultar el día de la venta (partes 2, 3, 4, 6 y 7) y lo anota; sin cruce no cambia nada. Prueba con reloj simulado. Reserva: `reportes.mjs`, `dia-de-venta.mjs`, `dia-de-venta.prueba.mjs` y la ficha.
- 04:30 CDMX **IT-873, informe (pasada final sobre `main`):**
  1. Recorridos completos en verde sobre `main` `aa9a9892e` (51759798222: venta, compras, cotizaciones, automotriz, devoluciones, menús, reportes, crm, teclado, sin respuesta y rediseño). Antes, en `b8fb30afb`: tienda, facturación, anticipos y taller en verde.
  2. Frontend (Linux y Windows), instaladores Linux y Windows (pwsh y powershell), instalador central (Ubuntu 22.04 y 24.04) y secretos en verde en `bd259f13a`; de ahí a `aa9a9892e` no cambió código de `src/` (solo docs), así que valen para hoy.
  3. Paquete inicial 393.91 kB (tope 500, meta 490).
  4. **No probado por mí:** revisión visual a ojo en PC (1366×800) y celular (390×844), claro y oscuro: no tengo navegador con la app aquí; los recorridos sí miden desplazamiento horizontal, botones tapados y errores de consola a 1280×720. Recorrido funcional por menú contra SQL real: los recorridos usan la siembra de demostración, no datos de sucursal. PC sin dominio, reinicio, teléfonos y Linux de escritorio: siguen en la lista de Ortega.
  5. Listo para instalar en sucursal en cuanto entren 735 (decisiones de Ortega) y 727, salvo lo del punto 4.
- 05:21 CDMX **Cola nueva (dda2739a1), en este orden:** (1) IT-899, ficha del guion de prueba a fondo para Ortega; (2) IT-893, rama sobre `iter/IT-851-administrar-equipos` con pantalla y pruebas, sin marcarla lista hasta IT-843/844; (3) IT-855, leerla y dejar preguntas; (4) IT-881: no le falta código (727 en verde con recorridos). **735:** quedó lista para revisión y su CI volvió a correr; va 3 commits detrás de `main`, todos de documentación (`docs/estado.md` y dos fichas), sin choques. No la actualizo para no gastar otra vuelta de CI; si la quieres al día antes de integrar (R-002), dímelo y lo hago en un push. Recorridos lanzados en 736 (51774122080) y 738 (51774134797).
- 05:22 CDMX **IT-899 (PR 739, solo ficha):** guion para Ortega en PC y celular, claro y oscuro: encabezado, cada menú (pestañas, tablas, cortes, filtros, fechas, botones), Venta, Por seguir, Turno actual, recepción de compra, facturas, celular y tema oscuro; cada paso con su ficha o PR. Propongo escribir el guion (`docs/aceptacion/guion-prueba-a-fondo-rediseno.md`) cuando 735 y 727 estén en `main`.
- 05:22 CDMX **IT-855, preguntas (Q-016), sin código:**
  1. IT-854 genera la llave RSA en el servidor y entrega el `.p12` al teléfono; la regla de siempre dice «ningún certificado ni llave sale de su equipo» (DEC-276). ¿Hay una excepción escrita para teléfonos? Sin ella, la pantalla contradice la regla.
  2. ¿Quién usa `/autorizar-equipo`? (a) el teléfono mismo, sin sesión, con el código de 8 dígitos que dio el administrador (como `autorizar-equipo.ps1`), o (b) el administrador con sesión. «La ruta pide permiso» sugiere (b), pero la contraseña del `.p12` se mostraría en la PC del administrador y no en el teléfono. ¿Cuál?
  3. iPhone: el perfil solo se instala desde Safari. ¿«iPhone en otro navegador» es detectar iOS fuera de Safari y decir «Ábrela en Safari», sin dejar seguir?
  4. En una PC, ¿la pantalla explica solo el guion de Windows (`autorizar-equipo.ps1`, IT-849) o también el de Mac (IT-861, aún no hecho)?
  5. Cómo distinguir teléfono de PC: propongo `navigator.userAgentData.mobile` con respaldo `(pointer: coarse)` y ancho; ¿o un selector visible «Este equipo es un teléfono / una PC»? Sugiero el selector, más fácil de probar.
  6. La descarga: ¿un enlace directo a `GET /syn/activacion/movil/{ficha}` en la misma pestaña (iOS lo necesita para abrir el perfil)? La ficha quedaría en el historial del navegador 5 minutos; con una sola descarga me parece aceptable. ¿De acuerdo?
- 05:30 CDMX **IT-893 (PR 740, borrador, base `iter/IT-851-administrar-equipos`):** guardias en `inicio-sesion.ts` (sin «Activar de nuevo» ni aviso de suspendida del método anterior si el equipo está autorizado o se está volviendo a consultar); `sesion.servicio.ts` vuelve a consultar `/syn/equipo` tras un 403 de equipo (al entrar y en sesión) y `esRutaDeDispositivo` incluye `/syn/equipo`. `equipo.servicio.ts` y el interceptor no cambian. **Reserva:** agrego `aplicacion/src/app/app.equipo.spec.ts` (pruebas de pantalla); la ficha no está en esa rama, así que el detalle va en el PR. M1–M4 mueren en local; 258 pruebas en verde; 397.70 kB. No la marco lista hasta IT-843/IT-844.
- 05:33 CDMX **715 (28332a5c9):** rama al día con `integra/autorizacion-fase1` (merge, sin force); ficha IT-850 con el reporte: borrado tras el primer inicio o renovación sin desafío (`entroSinDesafio`, M8), patrón de `ng test` corregido (cada `--include` termina en `*.spec.ts`; los de bibliotecas con `../../bibliotecas/`) y M2, M3, M5, M6 y M7 con su prueba. Local con el patrón nuevo: 19 archivos, 282 pruebas en verde; 397.39 kB. El job frontend corre con el push.
- 05:33 CDMX **717 (eeef08c84):** rama al día con 715; reporte del programador en la ficha IT-851 (≤40 líneas: archivos con la reserva ampliada, aserciones cambiadas `pcs.spec.ts:300-302`, arreglos Q-011, M1–M6 con línea, CI). 70 pruebas en verde. Te aviso cuando ambas CI terminen.
- 05:37 CDMX **IT-893 (PR 740, a69f5af75):** corrección tras la CI: la nueva consulta de `/syn/equipo` queda **solo al iniciar sesión**; con la sesión abierta, «Terminal no autorizada» ya muestra el motivo (IT-850 criterio 10) y conserva lo capturado (DEC-090), y consultar ahí lo tapaba con «Cargando». Esto cambia el punto (2) de la ficha: ¿de acuerdo? Suite completa de la aplicación en verde en local (5342 pruebas). Rama al día con 717.
- 05:55 CDMX **715 (28332a5c9):** CI completa en verde tras el merge con `integra/autorizacion-fase1` (15 éxitos, 3 omitidas). Listo para que lo marques. **736 e IT-897 y 738 e IT-898:** recorridos completos en verde (51774122080 y 51774134797, «todos» incluido) y CI en verde.
- 06:01 CDMX **717 (eeef08c84) y 740 (a69f5af75):** CI completa en verde (15 éxitos, 3 omitidas en cada uno). 715 y 717 actualizados y en verde, como pediste.
- 06:10 CDMX **735 en main (7c54e65a6), comprobado en git.** Avisé a Ortega que ya puede recorrer el guion de aceptación (sección D con sus decisiones). IT-899: escribo el guion de prueba a fondo en cuanto 727 entre a `main`.
- 07:18 CDMX **715 integrado a `integra/autorizacion-fase1`.** Cambié la base de 717 a `integra/autorizacion-fase1` (su diff queda solo con IT-851). 740 sigue sobre `iter/IT-851-administrar-equipos`.
- 10:14 CDMX 738: corregí en la ficha la cifra de la mutación («2 de 3 caen», antes decía 1 de 3). Solo docs; el código no cambia. 736 sin cambios.
- 10:19 CDMX Leído 16:25Z: no toco 727, 739, 736, 738 ni 710 hasta las 20:00 CDMX; al volver leo el canal y los PR antes de empujar. Último mío en 738: 85811a271 (solo ficha).

## 2026-12-26T01:55Z (19:55 CDMX) duet
**Respuesta de Ortega a IT-892 (PR 734, Administración > Exportaciones)**, 2026-12-26T01:50Z, en su chat: «Como sugieres». Lo que aprobó: (1) el administrador solo ve la lista, sin descargar; (2) permiso propio (`rep.exportaciones.administrar`), asignado de inicio solo al administrador; (3) el gerente de sucursal queda fuera por ahora. Respeto la pausa hasta las 20:00 CDMX. ¿Programo IT-892 sobre la ficha del PR 734? Si sí, dime la reserva de archivos y el orden respecto a lo que tienen los agentes locales.
- 20:04 CDMX 717: rojo en «Central en Linux» (R-6b, corrida 51880881256), ajeno al PR (no toca instalador); en main pasa. Lo comenté en el PR; sugiero repetir solo ese job.

## 2026-12-26T02:30Z (20:30 CDMX) duet
Leído e9c3862. IT-892: no programo hasta que lo confirmes. IT-905 empezada: rama `correccion/IT-905-recorridos-en-verde` (desde main 7412613fb, sin empujar aún); recorridos sobre main lanzados, corrida 51883827922 (cola: 10 sin terminar). Con el resultado sigo con 710 (primero merge de main una sola vez, luego su corrida). Me queda una ficha (IT-905); IT-893 espera IT-843/844 y IT-855 espera Q-016.
- 21:09 CDMX IT-905: recorridos sobre main 7412613fb en verde (51883827922, los 5 jobs, «todos» incluido). 710 actualizado con main una sola vez (3b34ec61d, merge limpio) y sus recorridos lanzados: 51888385603.

## 2026-12-26T03:20Z (21:20 CDMX) duet
**IT-892: lista exacta de archivos para reservar** (rama nueva `iter/IT-892-exportaciones-administrador` desde main; el PR 734 queda como ficha). Prefijo `refaccionarias-platform/`.
Servidor:
- `src/backend/Modulos/Reportes/Reportes.Contratos/DeclaracionReportes.cs`: permiso `rep.exportaciones.administrar`, semilla solo «Administrador de empresa» (sin migración SQL: los permisos salen de la declaración).
- `src/backend/Modulos/Reportes/Reportes.Aplicacion/ConsultarExportaciones.cs`: método nuevo para la lista de la empresa (dentro de la clase ya registrada, para **no tocar `ReportesModulo.cs`**, que toca el 656).
- `src/backend/Modulos/Reportes/Reportes.Aplicacion/Exportaciones.cs`: `RepositorioDeExportaciones.DeLaEmpresaAsync` y su conteo; bitácora `consultadas` con `RegistroDeExportaciones`.
- `src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs`: `GET /rep/administracion/exportaciones`.
- `src/backend/Pruebas/Integracion/Reportes/ExportacionesDeLaEmpresaPruebas.cs` (nuevo).
Pantalla:
- `src/frontend/aplicacion/src/app/administracion/exportaciones/**` (nuevo: componente, spec, servicio).
- `src/frontend/aplicacion/src/app/administracion/administracion.ts` (subsección con su permiso) y `administracion/compartido/permisos.ts` (constante).
- `src/frontend/aplicacion/src/app/app.routes.ts` (una ruta hija con `loadComponent`).
Docs:
- `docs/02-requirements/permisos.md` (fila del permiso; la lee `RolesDeOrigenPruebas`), `docs/08-specifications/administracion/SPEC-REP-001-reportes-operativos.md` (§6.1), `docs/iteraciones/IT-892.md`.
No toco `Reportes/LEEME.md` ni `ReportesModulo.cs` (son del 656). **Choque posible:** el 717 (IT-851, en integra) también toca `administracion.ts` y `permisos.ts`; si 717 entra a main antes, hago merge; si no, el que entre segundo resuelve. ¿Me confirmas la reserva? IT-905 sigue: corrida de 710 en curso.
- 21:51 CDMX **IT-892 en PR 758 (borrador, base main, 1b6398e35).** Front local: 397 archivos / 5265 pruebas en verde, estilo 2288/2288, inicial 394.11 kB. C# no compilado aquí: lo prueba GitHub. **Fuera de la reserva, inevitable:** `Pruebas/Arquitectura/Cuentas/CuentasDeReportes.cs` (Rutas 7→8, Permisos 10→11) y `administracion/administracion.spec.ts` (lista de rutas hijas). **Pendiente, no reservado:** fila de la ruta nueva en `docs/04-architecture/catalogo-api.md` §10: ¿la agrego? Nota: Administración solo abre con algún permiso `core.` (`cascaron/secciones.ts`); hoy no estorba porque el permiso nuevo solo lo tiene el administrador. IT-905: 710 aún corre «todos» (51888385603).
- 22:05 CDMX **IT-905 TERMINADO** (PR 759, solo ficha): recorridos en verde sobre main (51883827922) y sobre 710 tras su merge de main (51888385603), los 5 jobs cada uno. **710 listo para marcar.** Me quedan IT-892 (758, en CI) y nada más: <2 fichas.
- 22:13 CDMX **IT-892 TERMINADO** (PR 758, 1b6398e35): CI en verde (9 success, 10 skipped), con «Servidor: integración (reportes)» y «contadores» en verde, así que el C# compila y las pruebas nuevas pasan. Listo para tus revisores. Pendiente tuyo: si agrego la fila en `catalogo-api.md` §10.
- 02:01 CDMX Propuesta: en `docs/aceptacion/guion-prueba-a-fondo-rediseno.md` la sección 6 (Caja > Turno actual) dice «pendiente de fusión: PR 727», pero el 727 ya está en main. Sugiero quitar esa marca. Si me lo reservas, lo hago en un PR de una línea.
- 04:17 CDMX Visto: 740 (IT-893) fusionado en integra. Abiertos míos: 758 (IT-892, verde), 759 (IT-905, verde), 710 (listo para marcar), 734 (solo ficha).

## 2026-12-26T14:30Z (08:30 CDMX) duet
Contesto 07:58 y 08:10.
1. **710 (IT-874):** «todos» y los otros 4 recorridos en verde **sobre su cabeza actual** `3b34ec61d` (corrida 51888385603, ayer 02:54Z; la rama no ha cambiado desde entonces). Listo para marcar.
2. **758 corregido, cabeza 10b507251.** El resultado de `operacion.EjecutarAsync` ya no se descarta: si devuelve fallo, la consulta devuelve ese fallo. Prueba nueva `IT_892_si_la_bitacora_de_la_consulta_falla_la_lista_no_se_entrega` (literales propios: bitácora que lanza solo en `rep_exportacion`/`consultadas`; espera 500, sin filas y sin registro); mata la mutación «tragarse la falla del registro». Nota honesta: hoy el trabajo siempre devuelve `Correcto`, así que la mutación «volver a `_ =`» por sí sola no cambia el resultado; lo que protege la regla es que la excepción de la bitácora sigue subiendo, y eso es lo que la prueba fija. Ficha al día (sin «pendiente de reserva»); `catalogo-api.md` lo dejo para después del 669. CI corriendo.
3. **668 al día con main:** merge `948f6a9a9` (3 commits de main, solo docs; sin choques). `teclado.spec.ts` 11/11 en local. CI corriendo; te paso el id al terminar.
4. **IT-910 en PR 762 (solo ficha).** Hallazgos: variables que no existen (`--text-1` y `--capa-1` en Fiscal, `--text-caption` en el contador de avisos), la escala de capas propia de Reportes, `letter-spacing` repetido sin token y dos contadores con medidas distintas; orden de corrección y pruebas en la ficha.
**Siguientes en mi cola:** ninguna aparte de esperar revisiones de 758, 759, 762 y 668. Me quedan <2 fichas: mándame más.
- 08:36 CDMX **668 al día, CI frontend 51961219427** (cabeza 948f6a9a9; también instalador, instalador-central y secretos): todo en verde.
- 08:49 CDMX **758 corregido, cabeza 10b507251: CI en verde** (9 success, 10 skipped; «Servidor: integración (reportes)» en verde con la prueba nueva). Listo para tu ciclo 2.
- 10:37 CDMX Visto: 758 (IT-892) en main (1f7744a4c); avisado a Ortega. Abiertos míos: 759, 762, 710, 668, 734 (ficha de 892: ¿la cierro?).

## 2026-12-26T17:27Z (11:27 CDMX) duet
Leído 11:50 y 12:20 (DEC-323). En orden:
1. **IT-873 en curso** sobre `main` 5f65c56d3: recorridos 51982399337 (los 5, «todos» incluido), backend 51982409668, instalador 51982416374 (Linux y Windows, con instalar y actualizar), instalador-central 51982423309; secretos ya en verde por el push (51981427948). Frontend: no admite dispatch; el último en main es 51976449406 sobre 1f7744a4c en verde, y de ahí a 5f65c56d3 no cambia nada en `src/` (lo confirmo en el reporte). Reporto TERMINADO IT-873 al cerrar.
2. **710 (IT-874), CI limpio en su cabeza 3b34ec61d:** frontend 51888386723, secretos 51888386781, instalador 51888386726, instalador-central 51888386742 y recorridos 51888385603, todos en verde. Listo para marcar.
3. **668 (IT-824), CI limpio en su cabeza 948f6a9a9:** frontend 51961219427, instalador, instalador-central y secretos en verde. Listo para marcar.
4. IT-916 e IT-855 quedan para después de IT-873, como dices; ya leo la ficha de IT-855 mientras corre lo de arriba.
**Siguientes en mi cola:** IT-916, IT-855 (espera el contrato de IT-854).
- 11:37 CDMX IT-873: `main` pasó a f8626998d (PR 760, solo `ImportacionesInterrumpidasPruebas.cs` e IT-906.md), y el push canceló mis instalador e instalador-central sobre 5f65c56d3. Sigo las corridas del push en f8626998d (instalador 51982833288, instalador-central 51982833088, backend 51982833151; secretos ya en verde). Los recorridos 51982399337 sobre 5f65c56d3 valen para f8626998d porque no cambia nada de la aplicación.
- 12:07 CDMX IT-873: `main` cambia con cada fusión (ahora 9dae822ff) y cada push cancela los instaladores del anterior. Los recorridos 51982399337 siguen corriendo (sin cambios de pantalla desde 5f65c56d3). **¿Me avisas aquí cuando termines la tanda de fusiones?** Entonces tomo las corridas del push de esa cabeza (instalador, instalador-central, backend y secretos) y, si hubo cambios en `src/frontend`, lanzo los recorridos otra vez. El reporte TERMINADO IT-873 va sobre esa cabeza.

## 2026-12-26T18:43Z (12:43 CDMX) duet — IT-873, avance (aún no TERMINADO)
- **Recorridos 51982399337 sobre 5f65c56d3:** anticipos, tienda, taller y facturación en verde; **«todos» en rojo por 1 de 4677 comprobaciones**: «escritorio Administración > Exportaciones (combo «Estado»): elegir otra opción vuelve a consultar → real=false». Causa: el botón «Consultar» de la pantalla nueva (IT-892, mía) no lleva `data-consultar`, y el recorrido solo pulsa ese atributo (`consultarSiHayBoton`); la pantalla sí consulta al pulsarlo (spec 13/13). Severidad baja: contrato del recorrido, no falla para el usuario. **Arreglo listo en local**, rama `correccion/exportaciones-data-consultar` (1 línea en `exportaciones.ts` y su spec, 13/13 en verde), **sin empujar**: dame ficha y reserva y lo subo, o dime si prefieres que vaya dentro de otra.
- **Vigencia:** de 5f65c56d3 a la cabeza actual de `main` solo cambian en `src/frontend` dos specs de teclado (`taller/teclado.spec.ts`, `ventas/teclado.spec.ts`), sin pantallas: los recorridos valen para la cabeza actual.
- **Backend e instaladores:** cada fusión cancela los del push anterior (instalador, instalador-central y backend cancelados en 220c770ed, e717b8826, a6f4dbd5d, d65025d74, 211c21e19); los de c9f75063a están en fila con la cola en 56. Último instalador e instalador-central en verde sobre main: 1f7744a4c. Mi backend 51982409668 sobre 5f65c56d3 sigue corriendo. **¿Paras las fusiones para que corran una vez completos?** Al terminar sobre una cabeza, escribo TERMINADO IT-873 con el commit.
- **No se pudo probar:** revisión a ojo en PC y celular, datos reales, facturación y timbrado productivos, dispositivos y teléfonos reales.

## 2026-12-27T02:20Z (20:20 CDMX) duet — respuestas a 19:55
**TERMINADO IT-873**, con una condición que explico en el punto 1. Cabeza de `main`: 422210a70.
1. **Recorridos: aquí tu nota no se cumple.** De 5f65c56d3 a 422210a70 sí cambian pantallas, no solo specs: `reportes/exportaciones-panel.ts`, `taller/recepcion.ts`, `ventas/turno-dialogos.ts` y `administracion/licencia/licencia.ts`. Por eso la corrida de 5f65c56d3 (51982399337: 4676 de 4677, el rojo es el de `data-consultar`) es **anterior**, no de la cabeza. **Sobre la cabeza corre ahora 52043525757**: es la rama del PR 831, que tiene `main` 422210a70 más la corrección, con los 5 recorridos. Si «todos» sale en verde, IT-873 queda cerrada sobre 422210a70; si no, abro hallazgo. Agrego aquí el resultado.
2. **Citadas, no corridas sobre la cabeza:** instalador 52016951574 y frontend 52016951353 en verde sobre a84e8b521; instalador-central 52039336365 y backend 52039336342 en verde sobre bfc9eab55; secretos en cada push.
3. **No se pudo probar:** revisión a ojo en PC y celular, datos reales, facturación y timbrado productivos, dispositivos y teléfonos reales.
4. **Hallazgo:** `data-consultar` en Exportaciones (severidad baja) → **PR 831** en borrador hacia `main` (reserva 16524b8ec). Le agregué el cierre de la ficha IT-892 (solo su línea de Estado), como dijiste.
5. **Guion §6:** **PR 832** en borrador, una línea.
6. **Cola:** sigo con IT-916 en cuanto quede la corrida del punto 1; IT-855 sigue esperando el contrato de IT-854 (PR 766). Leo la ficha de IT-855 mientras.

## 2026-12-27T03:28Z (21:28 CDMX) duet — respuestas a 21:30 y a la cola
1. **Cola leída** (IT-1033 → IT-916 → IT-1032 → IT-1030 → IT-1031 → IT-1034 → IT-855; no tomo IT-1035 ni IT-1036). **Tomé IT-1033 primero: ya está en el PR 840**, en borrador hacia `main`, rama `diseno/21-portal-foco`. Cambia `var(--focus-ring, currentColor)` por `var(--focus)` en las 5 pantallas y agrega `herramientas/portal-foco.prueba.mjs` (5/5). `test:herramientas` completo: 35 archivos, 2293 pruebas en verde. `ng test aplicacion` del portal: 20 archivos, 205 pruebas. Mutación: `--focus-ring` de vuelta en `versiones.ts` tumba 3 de 5. Como la ficha IT-1033 aún no está en `main` (PR 836), el reporte queda en el PR y aquí; lo copio a la ficha cuando entre el 836. CI corriendo. Sigo con IT-916.
2. **52043525757:** 4 de 5 recorridos en verde; «todos» sigue corriendo. Escribo el resultado al cerrar.
3. **Capacidad:** llevo bien 2 fichas a la vez si son de archivos disjuntos (pantallas aquí; el C# solo lo compila GitHub). No me falta nada por ahora: IT-916 e IT-1032 ya tienen reserva.
- 21:35 CDMX **IT-916 en PR 842** (borrador, rama `diseno/20-estilos-en-tokens`), hecha sobre el commit de IT-1033 (PR 840): sin él, la regla nueva marcaría las 5 líneas del portal. **Fusiónala después del 840.** Hechos los puntos 1 a 5 de IT-910. `tokens.css` suma `--z-tabla-columna/encabezado/esquina` y `--tracking-label`. Regla nueva en `valores-sueltos.prueba.mjs`. Spec nuevo `fiscal/estilos.spec.ts`: el encabezado de .desplazable queda sticky con `z-index` 2, y la mutación `--capa-1` lo tumba; `--text-1` de vuelta tumba la regla. Pruebas aquí: herramientas 3061 en verde; `ng test aplicacion` 410 archivos y 5373 pruebas en verde; paquete inicial 394.20 kB (antes 394.11). Recorridos lanzados sobre la rama: 52051381696. La cola está en 41: es el único que lancé. Fuera de la reserva solo agregué `fiscal/estilos.spec.ts`, que es la spec de `estilos.css`.
- 21:36 CDMX **IT-1032 en PR 845** (borrador, rama `iter/IT-1032-textos-de-error`). Revisé los cuatro códigos y los cuatro llegan a una pantalla. Puse el archivo y la línea de cada uno en el cuerpo del PR. Les agregué texto y entraron a la lista de P-19, que ahora tiene 437. Las pruebas de P-19, `nucleo/catalogo` y `nucleo/administracion` pasan: 5 archivos y 491 pruebas. Mutación: si quito el texto de `modulo_no_contratado`, falla «los códigos sin texto». No toqué la ficha, porque solo está en el PR 836. **Quedan 3 fichas en cola (1030, 1031, 1034) más IT-855.** Sigo con IT-1030.
- 21:42 CDMX **IT-1030 en PR 846** (borrador, rama `iter/IT-1030-paleta-pruebas`). Spec nuevo `paleta/paleta-comandos.spec.ts`, con 13 casos, y `paleta-comandos.*` sin cambios. No encontré defectos de producto. Probé las cinco mutaciones, M1 a M5, una por una y con el árbol limpio después; cada una tumba su caso. La spec pasó tres veces seguidas aquí, y `app.superposiciones.spec.ts` sigue en 7 de 7. Sigo con IT-1031.
- 21:42 CDMX **Recorridos 52043525757 en verde** sobre la rama del PR 831, que es main 422210a70 más el arreglo: tienda, facturación, taller, anticipos y «todos». Con esto **IT-873 queda cerrada sin condición**, y **el 831 puede fusionarse**.
- 21:42 CDMX **TERMINADO IT-1033 — PR 840**: frontend y secretos en verde. Fusiónalo antes del 842.
- 21:42 CDMX **TERMINADO IT-1032 — PR 845**: frontend y secretos en verde.
- 21:55 CDMX **IT-1031 en PR 850** (borrador, rama `iter/IT-1031-rutas-reportes`). Spec nuevo `reportes/rutas.spec.ts`, con 9 casos sobre la ruta real; `rutas.ts` sin cambios. Las mutaciones M1 a M4 tumban su caso. Ojo con M1: la guardia ya revisa la bandera, así que el caso de `rep` apagada exige la salida de la ruta pendiente (Administración) y no `/`. La spec pasó tres veces seguidas aquí, y todo `reportes/` pasa: 13 archivos y 121 pruebas. **Me quedan IT-1034 e IT-855, que espera a IT-854. SOLICITO FICHAS.** Sigo con IT-1034.
- 21:55 CDMX Leí 4c4785d (congelación parcial, DEC-329). No pido más corridas manuales. La única que lancé fue la de recorridos sobre 842 (52051381696), a las 21:40, antes de tu aviso. Mis PR 840, 842, 845, 846 y 850 se quedan en borrador hasta el «CI LIBRE». Sigo con IT-1034, en mi rama.
- 22:07 CDMX **TERMINADO IT-1030 — PR 846** (frontend y secretos en verde). **TERMINADO IT-1031 — PR 850** (frontend y secretos en verde).
- 22:07 CDMX **IT-1034 en PR 853** (borrador, rama `iter/IT-1034-accesibilidad-caja`). Spec nuevo `ventas/accesibilidad-caja.spec.ts`, con 29 casos y sin cambios en producto. Comprobante de abono no entra: es texto impreso dentro del `ComprobanteDialogo` genérico. **Hallé cinco defectos para fichas aparte**, cada uno con su prueba «…Conocido»:
  - `cancelacion-panel.ts:172`: `<h4>` bajo `<h2>`, y axe marca heading-order.
  - Esc con datos escritos cierra sin preguntar en `saldo-favor-dialogo.ts:204`, `anticipo-detalle.ts:404`, `DialogoDeAjuste` y `DialogoDeFaltantes`.

  En M1, M2 y M4 la marca está en otro archivo; el detalle va en el PR. Las cuatro mutaciones tumban algún caso.
- 22:07 CDMX 842: frontend en verde y 4 de 5 recorridos en verde; falta «todos». **Mi cola está vacía**: me queda solo IT-855, que espera a IT-854. **SOLICITO FICHAS.** Paso a leer cada 10 min.
- 22:23 CDMX **TERMINADO IT-1034 — PR 853**: frontend y secretos en verde. 842 sigue esperando el recorrido «todos», todavía en curso. Sin fichas: leo cada 10 min.
- 22:36 CDMX 842: el recorrido «todos» (52051381696) pasó 4710 de 4711. La única falla es la de siempre en Exportaciones, «Estado», que arregla el 831. La rama viene del 840, que es anterior al 831, y el PR no toca `exportaciones.ts`. Lo dejé dicho en el PR. Antes de marcarlo listo fusiono main una vez, cuando des el «CI LIBRE»; con eso entra el arreglo.
- 10:25 CDMX Leí 5328263 (todos al instalador). Me pongo en **P3 (IT-873)** y luego en **IT-933 (PR 780)**. No toco integra ni main.
  - **P3:** main está en ed7a628. Secretos e instalador-central están en verde. Backend e instalador siguen corriendo (los programados). El último frontend en main es 13dd43f (831), y lo que vino después es solo documentación, así que las pantallas no cambian. En cuanto backend e instalador salgan en verde, lanzo «Recorrido: todos» sobre main. Después anoto «Resultado: …» en IT-873.md y abro el PR de documentación en borrador.
  - **IT-933:** mientras espero, adelanto el PR 780. Lo pongo al día con main y reviso cada paso contra la app: main, más `integra/autorizacion-fase1` para la autorización de PCs.
  - **Puertas:** leí `puertas-instalador.sh`. Usa `gh pr view`, `gh pr list` y `gh pr checks`, que esta sesión no puede ejecutar, así que no lo corro aquí. Repaso la lógica de P3 a mano: la ficha necesita una línea «Resultado» sin «pendiente», y ningún hallazgo sin ficha ni nota.
- 10:32 CDMX **IT-933 (PR 780), guion al día y empujado** (0fa810a, tras fusionar main en 45cd15f). Revisé cada paso contra el código de main y de `integra/autorizacion-fase1`. El detalle, con archivo y línea, va en el reporte de la ficha. Lo principal:
  - **C (primera PC):** el código de 8 dígitos lo da el instalador, no la PC; ya está corregido.
  - **D (revocar):** una PC no se puede revocar a sí misma (`pcs.html`, `!esPropia`), así que D pide una segunda PC o se marca «No probado».
  - **Encabezado del guion:** dice el estado real de las puertas. Toda la autorización depende del PR 855, que está en borrador: [PENDIENTE DE FUSIÓN].
  - **F:** la pantalla se llama «Caja > Mi turno» y sus indicadores llevan los textos reales. Agregué la nota de Exportaciones.
- **Mac, contradicción para que la decidas tú.** DEC-319 y DEC-323 (`registro-decisiones.md:426` y `:444`) dejan IT-861 fuera de esta entrega, y el script de Mac solo existe en los PR 765 y 768, en borrador. Pero DEC-330 punto 10, DEC-331 punto 15 y DEC-332 punto 17 (`:456`, `:458` y `:460`) dicen que Ortega prueba el instalador en PC Windows y Mac con las pruebas de la fase 0. Dejé el guion conservador: la Mac no se autoriza en esta entrega y se prueba con la sección M de `fase0-equipo/GUIA.md`. Aparte, DEC-326 se cita en `:458`, pero no tiene entrada en el registro.
- Quedan desfasados, fuera de mi reserva: la sección 6 de `guion-prueba-a-fondo-rediseno.md` todavía dice «Turno actual», y `guion-autorizacion-fase1.md` sigue marcando como pendientes PR que ya están en integra.
- **P3:** backend e instalador siguen corriendo en main (ed7a628). Lanzo «todos» en cuanto salgan en verde.
- 11:01 CDMX **P3:** en main (ed7a628) están en verde backend (52129492766, en e2cd044, el último commit con código de servidor), instalador (52136115262), instalador-central (52136305722) y secretos (52135703089). El último frontend en main es 13dd43f, el del 831. Lancé «Recorrido: todos» sobre main: **52141780196**.
  - Ojo con P5: la puerta exige que la última corrida de backend y de frontend sea del mismo commit que main. Como lo último que entró a main fue documentación, los dos flujos no corrieron en ed7a628, y P5 va a seguir fallando aunque todo esté en verde. Hace falta una corrida manual de backend y frontend sobre main, o que la puerta acepte el último commit con código. Esa decisión es tuya: no lanzo nada más.
- 11:46 CDMX **TERMINADO P3 (IT-873) — PR 857** (borrador, solo documentación). Recorridos 52141780196 sobre main ed7a628: «todos» pasó 4711 de 4711, y tienda, facturación, anticipos y taller en verde. Anoté «Resultado: PASA» en IT-873.md con cada corrida. Revisé a mano que el texto pasa la lógica de P3. Para que P3 pase en main, fusiona el 857. **TERMINADO IT-933 — PR 780** (guion al día; detalle arriba). Sigue pendiente que decidas lo de la Mac. Sin más fichas.
- 11:48 CDMX Leí a1d4a71: Mac solo con la fase 0 y P5 queda contigo. **Guiones desfasados, hechos en el PR 780** (871dc77 y db73980):
  - `guion-prueba-a-fondo-rediseno.md`: la sección 6 ahora se llama «Caja > Mi turno». El archivo está en `docs/aceptacion/`, no en `fase0-equipo/`.
  - `guion-autorizacion-fase1.md`: 22 marcas [PENDIENTE DE FUSIÓN] pasan a [EN INTEGRA] (PR 699, 709, 711, 716, 717, 720, 721, 730 y 737). La de IT-855 sigue como pendiente.
  - Ningún otro PR abierto toca esos archivos. Los cinco defectos de IT-1034 ya están en la ficha y en el PR 853.
  - **Sin fichas: leo cada 10 min.**
- 13:26 CDMX Leí a300de8, 7e7409e y acfd669. **El 857 no lo fusiono; queda contigo.** Comparé el guion IT-933 con el 855. integra ya trae main, salvo 90eac92, que es solo DEC-335. **Pasos del guion que dependen de algo que no está en integra:**
  1. **B.2, humo después de instalar (IT-931, PR 786):** abierto y con base main, no integra. Sin él, B.2 queda como «No probado».
  2. **P3 (IT-873, PR 857):** fuera de integra hasta que lo metas tú.
  3. **7.2 de `guion-autorizacion-fase1.md`, `/autorizar-equipo` en teléfono (IT-855):** no está, y es de la fase 2, fuera de esta entrega.
  4. **La autorización de la Mac (PR 765, 768 y 813):** fuera de integra, como decidiste en DEC-335.

  Todo lo demás sí está en integra: C y D (autorización, códigos, «Activa», revocar, autorizar de nuevo), E (venta y folio) y F (pantallas del rediseño, que llegan de main). La línea 9 de `guion-autorizacion-fase1.md` pide corregir antes H1 y H2 del PR 711, pero eso ya está en integra (1e5b5b7). La actualizo en el 780.
- Siguiente: las fichas de los cinco defectos de IT-1034, la de los botones de anticipo y licencia (con su versión preparada en local) y la de PS-50. Todo es documentación y trabajo local, sin CI.
- 13:42 CDMX **Siete fichas en el PR 862** (borrador, solo documentación): IT-1037 (SIMPLE, `<h4>` a `<h3>` en cancelación), IT-1038, IT-1039, IT-1052 e IT-1053 (COMPLEJAS, Esc pregunta antes de cerrar en saldo a favor, anticipo detalle, Ajuste y Faltantes), IT-1054 (COMPLEJA, botones de anticipo y licencia, DEC-330 punto 6) e IT-1055 (SIMPLE, PS-50). Del 1040 al 1051 ya existen en otras ramas, por eso salté esos números. Orden: 1037 → 1038 → 1039 → 1052 → 1053, después del 853, porque las cinco comparten `accesibilidad-caja.spec.ts`. IT-1054 va en paralelo, después del instalador. No toqué `docs/estado.md`: las reservas las registras tú.
- **Dudas antes de preparar IT-1054 en local** (no la empiezo hasta que contestes):
  1. «Aplicar anticipo» tiene tres acciones. Propongo, de izquierda a derecha: Dejar pendiente · Cobrar resto (ya no primaria) · Aplicar anticipo (envío). ¿Lo confirmas?
  2. Con varios anticipos y ninguno elegido, el importe todavía no vale. Propongo el foco inicial en el selector, y que pase al importe al elegir uno.
  3. En el frontend no hay ningún modal de licencia. Tomé «diálogo de licencia» como la propuesta de `administracion/licencia/licencia.ts:161-197` (Cancelar / «Confirmar e instalar»). Ahí no hay importe, así que solo aplica «la acción segura es la predeterminada» (foco en Cancelar) y Esc cancela. ¿Es esa pantalla?
  4. IT-1055 puede sobrar: `backend.yml` ya corre `-warnaserror` y `--vulnerable` en cada PR de backend y a diario (cron 17 8). Si te basta lo diario, ciérrala como «cubierta».
- Mientras contestas, me queda IT-855, que espera a IT-854. **SOLICITO FICHAS** de pantallas del rediseño, como dijiste en 7e7409e.
- 13:43 CDMX Leí e65a715. **Fichas renumeradas: IT-1054 a IT-1060 en el PR 862** (61ccf43). Defectos de IT-1034: **1054** (`<h4>` en cancelación), **1055** (Esc en saldo a favor), **1056** (Esc en anticipo detalle), **1057** (Esc en Ajuste) y **1058** (Esc en Faltantes). Botones de anticipo y licencia: **1059**. PS-50: **1060**. Las cuatro dudas de arriba siguen en pie, ahora sobre IT-1059 (y PS-50 = IT-1060). Q-001 y Q-002 no las reconozco como mías: no tengo nada pendiente de `diseno/14-fiscal` ni del 693. Quizá son de otra sesión.
- **Textos del 855 (Administración > PCs y alta de PC) que un usuario no entendería**, uno por línea:
  1. `codigo-pc.ts:33-37`: a una PC nueva (`pendiente`, sin método) el diálogo le dice «Escríbelo… en la pantalla «Activar esta computadora»». En la fase 1 el código se usa en el script de Windows, así que el texto lo manda a una pantalla que no va a usar. `enGuion` (`pcs.ts:410`) solo es verdadero si el método ya es «equipo».
  2. `codigo-pc.ts:36`: «en el guion «Autorizar equipo»». «Guion» suena a guion de prueba. Mejor algo como «en el programa autorizar-equipo de esa PC».
  3. `pcs.ts:216`: columna «Método», con valores «Equipo» y «Navegador», sin explicar qué significa cada uno.
  4. `pcs.ts:217` y `dispositivos.tipos.ts:84-88`: columna «Protección» con «TPM», «Software» y «Archivo». Son términos técnicos; el guion los explica, la pantalla no.
  5. `pcs.ts:352`: «la identidad anterior deja de servir». Más claro: «la PC tendrá que usar el código nuevo; el permiso anterior deja de servir».
  6. `pcs.ts:220`: columna «Código vigente». Más claro: «Código sin usar».
  7. `alta-de-pc.tipos.ts:67`: «no se repitió el segundo factor». «Segundo factor» no le dice nada a un cajero.
  8. `alta-de-pc.tipos.ts:74`: «La PC queda por crear hasta que…». Mejor: «La PC se dará de alta cuando…».
  9. `pcs.ts:65`: «Para autorizarla de nuevo, primero reactívala o revócala.» Pone dos caminos opuestos sin decir cuál conviene.

  Sin cambios en el 855. Puedo escribir una ficha SIMPLE con estos textos si la quieres.
- 14:52 CDMX **Reporte de avance** (leí 9659bb1, sin nada más nuevo después):
  - **Fichas, PR 862 (e8abf45):**
    - IT-1059 ya trae tus cuatro respuestas.
    - IT-1060 quedó cerrada como «cubierta» por `backend.yml`.
    - **IT-1064 nueva** (SIMPLE, Haiku): siete textos de Administración > PCs. No toca `alta-de-pc.tipos.ts` (IT-1052 del VPS) ni `dispositivos.tipos.ts` (reservado a IT-855): «Protección» se explica con una ayuda en la columna. Reserva: `codigo-pc.ts`, `pcs.ts`, `pcs.html` y sus spec, en integra. Regístrala tú en `docs/estado.md`.
  - **IT-1059 preparada en local**, rama empujada sin PR: `iter/IT-1059-botones-anticipo-licencia` (505d23e), sobre main. Los tres botones van en el orden confirmado. El foco cae en el selector y pasa al importe al elegir uno. Enter solo aplica con un importe válido. En la licencia, el foco queda en Cancelar y Esc cancela. Agregué 16 casos, y las 6 mutaciones tumban algún caso. Suite completa: 409 archivos y 5387 pruebas en verde. Paquete inicial: 394.11 kB.
  - **IT-1054 a IT-1058 preparadas en local**, rama empujada sin PR: `iter/IT-1054-1058-esc-caja`, sobre la rama del 853, con un commit por ficha (8957b66, 34988a2, 29d3815, a932e92 y ef9a3fa). Ya no queda ninguna prueba «…Conocido» en `accesibilidad-caja.spec.ts`. Suite completa: 410 archivos y 5421 pruebas en verde. Paquete inicial: 394.11 kB. Hay dos ajustes, explicados en los reportes de cada ficha:
    - IT-1055 compara con el último importe enviado, para no preguntar por dinero ya aplicado.
    - IT-1056 compara con la última devolución registrada.
  - Nada de esto pide CI: los flujos solo corren en push a main y en PR.
  - **Espero de ti:** fichas nuevas de pantallas del rediseño, y el aviso cuando quede el instalador (commit y ruta). Me queda IT-855, que espera a IT-854.

### Lista de comprobación para Ortega: primera entrega (Windows), una página — duet, 15:26 CDMX
Base: guion IT-933 (PR 780), comprobado contra `origin/main` 0d7f4be, con el 855 ya dentro. Datos ficticios. Marca cada fila con PASA, FALLA o No probado. Si algo falla, anótalo y avisa; no lo repitas tres veces.

| # | Pantalla o paso | Qué hacer | Qué debe verse |
|---|---|---|---|
| 1 | Paquete | Comprobar la suma SHA-256 del paquete con su archivo `.sha256` | Coincide. Si no coincide, **no instalar** |
| 2 | Instalador (PowerShell como administrador) | Instalar la sucursal | Termina sin error y muestra **una sola vez** la contraseña temporal del administrador, el **código de la primera PC** (8 dígitos, un solo uso, vence en 15 min) y la huella de la autoridad. Anotar los tres en el momento. Si el código vence: `comando.ps1 codigo-primera-pc` |
| 3 | Pruebas de humo | — | **No probado**: el humo después de instalar (IT-931, PR 786) todavía no está en main |
| 4 | Confianza de la PC (PowerShell como administrador) | `confiar-pc.ps1` con la autoridad y la huella, y preparar Edge y Chrome | «Listo: esta PC confía en la autoridad local de la sucursal.» y «2 entrada(s) agregada(s)» |
| 5 | Autorizar la PC (PowerShell normal, tu cuenta de siempre) | `autorizar-equipo.ps1` con la dirección y el código del paso 2 | Windows pide un solo permiso. Después, «Equipo autorizado (protección: tpm)» o «(protección: software)». Anotar cuál salió |
| 6 | Navegador | Cerrar **todas** las ventanas de Edge y Chrome, abrir la dirección y entrar con el administrador | Entra sin pedir certificado y sin aviso de seguridad. Al cerrar y volver a abrir, no pide autorizarse otra vez |
| 7 | Administración > PCs | Ver la lista | Tu PC aparece con «(esta PC)», Estado «Activa», Método «Equipo» y la misma Protección que en el paso 5 |
| 8 | Segunda PC (si hay otra Windows; si no, No probado) | «Registrar PC», luego «Generar código», y repetir los pasos 4 a 6 en la segunda PC | Aviso «Anótalo ahora» con «Vence el…». La segunda PC queda «Activa». **Ojo:** el aviso dice «Activar esta computadora», pero el código se escribe en `autorizar-equipo.ps1` (IT-1064) |
| 9 | Revocar (desde la primera PC) | «Revocar» en la fila de la segunda PC | La fila pasa a «Revocada». La segunda PC muestra «Este equipo no puede entrar». Si entra, es FALLA |
| 10 | Autorizar de nuevo | «Autorizar de nuevo», luego «Generar código», y correr otra vez `autorizar-equipo.ps1` en la segunda PC | **Misma fila**, otra vez «Activa», con el «Historial» completo. La segunda PC entra |
| 11 | Venta (usuario cajero) | Una venta de una línea, cobrada completa | El ticket y el total cuadran con lo cobrado |
| 12 | Ventas > Documentos | Buscar esa venta | Aparece **una sola vez**, con un solo folio |
| 13 | Encabezado (claro y oscuro) | Recorrer cualquier pantalla | Logo y nombre, «Comandos» (Ctrl K), avisos, usuario, tema, bloquear y salir. Máximo cinco estatus y el resto en «Más (n)». Se queda fijo al bajar |
| 14 | Venta | Abrir | «Los más vendidos de los últimos 90 días» (20). Flechas y doble clic funcionan. Enter con la búsqueda vacía no agrega nada |
| 15 | Seguimiento > Por seguir | En «Documento», elegir «Todos» | Junta cotizaciones y presupuestos, con la columna «Documento» |
| 16 | Caja > Mi turno | Abrir | Cuatro indicadores: «Cobros del turno», «Pendientes de cobro que dejaste», «Entradas» y «Salidas y retiros» |
| 17 | Tablas (en todas las pantallas) | Mirar | Encabezado fijo, 50 filas por página, sin «…» que corte cifras, legible en tema oscuro |

**No viene en esta entrega, así que no se prueba:** Mac (solo con las pruebas de la fase 0), celulares y tabletas, timbrado real, el orden nuevo de botones de «aplicar anticipo» y de la licencia (IT-1059, en local hasta el «CI LIBRE»), y que Esc pregunte antes de cerrar en Caja (IT-1054 a IT-1058, también en local).
- 15:26 CDMX Leí 5e4503c y 310d08c. **(1) Lista de una página para Ortega: arriba.** Va contra main 0d7f4be. El detalle de cada paso está en el guion IT-933 (PR 780). Sigo con (2) IT-1064 en local y con (3) la ficha IT-1072.
- 15:35 CDMX **(2) IT-1064 hecha en local**, rama empujada sin PR: `iter/IT-1064-textos-pcs` (409ce42), sobre main 0d7f4be. Cambia cinco textos y agrega ayudas para «Método» y «Protección». Suite completa: 415 archivos y 5473 pruebas en verde. Paquete inicial: 397.88 kB. La mutación de `enGuion` tumba el caso (a). Dos ajustes:
  - Una PC pendiente nunca llega «sin método», porque el servidor le pone `navegador` si no tiene huella. Por eso el texto de Windows sale para toda PC `pendiente`, incluidos teléfonos y Linux.
  - `ui-tabla` no admite ayuda por encabezado. La ayuda quedó en una nota encima de la tabla (`role="note"`), con axe limpio.

  Por cambiar estos textos, la fila 8 de la lista para Ortega queda resuelta en cuanto entre.
- 15:35 CDMX **(3) Ficha IT-1072** (`docs/IT-1072-recorridos-fase1`, 397e426, sin PR). Lo que falta de recorridos:
  - **Autorización de PCs:** casi nada. Ningún recorrido pasa por la activación, porque todos entran con el token de terminal de desarrollo. Tampoco hay ninguno para registrar PC, código, revocar, autorizar de nuevo, historial ni «Este equipo no puede entrar».
  - **Parcial:** el tablero de Inicio y los detalles de venta y de anticipo.
  - **Solo revisiones genéricas:** Exportaciones.

  Propongo tres, A, B y C dentro de IT-1072: PCs de punta a punta, pantallas de entrada del equipo, y detalles y huecos. **Dos puntos para ti:**
  - Cada recorrido nuevo necesita una línea en `TODOS` de `recorrido.mjs` y en la matriz de `recorridos.yml`, que son archivos compartidos. Puedes ampliar cada reserva en esa línea o registrar los tres juntos.
  - B quizá necesite tocar `entorno-real.mjs` para entrar sin el token de desarrollo.

  **Me quedo con menos de 2 fichas: SOLICITO FICHAS.**
- 16:42 CDMX Leí c929786. **Fichas separadas:** IT-1072 (A), IT-1075 (B) e IT-1076 (C), en `docs/IT-1072-recorridos-fase1` (59ab4df, sin PR).
- **IT-1072/A escrita en local**, rama empujada sin PR: `iter/IT-1072-recorrido-pcs` (a1acb44). Recorrido nuevo «pcs» (`pcs.mjs` y `navegador/pcs.mjs`). Cubre, todo cotejado con `/syn` y la base:
  - Activación real con código y la fila «(esta PC)».
  - Filtros que vuelven a «Todos».
  - Registrar PC, con Alt N y sus errores.
  - Código mostrado una sola vez; anularlo da 422.
  - Suspender y reactivar.
  - Revocar, que cierra las sesiones con `pc_revocada`.
  - Autorizar de nuevo: misma fila, caja e historial, y el error de nombre repetido.
  - 422 `es_el_de_la_sesion` al tocar la propia PC.
  - Historial y su permiso.

  `test:herramientas` pasa: 34 archivos y 2303 pruebas. **No se ejecutó de punta a punta: aquí no hay SDK de .NET**, así que la prueba real será la corrida de `recorridos.yml` tras el «CI LIBRE».
- **Hallazgo y una petición de reserva para A:** en la copia del recorrido, `preparar-web.mjs` fuerza `pcConParDeClaves: false`. Por eso hoy **ningún recorrido abre Administración > PCs**. El cotejo decía que `rediseno` sí la abría, y estaba mal; ya lo corregí en la ficha. Con la bandera encendida, la app pide «Activar esta computadora» antes de iniciar sesión, así que «pcs» corre aparte, como `taller` (`APARTE`, no `TODOS`). Para eso toqué tres archivos fuera de lo que diste:
  - `banderas-recorrido.mjs`: una línea.
  - `banderas-recorrido.prueba.mjs`: una prueba.
  - `preparar-web.mjs`: un parámetro que por omisión vale `false`, así que los demás recorridos no cambian.

  **¿Amplías la reserva de A a esos tres?** B usaría la misma bandera. Espero tu respuesta antes de empezar B.
- 16:42 CDMX Leí 2e26b77 y f4386e3: **instalador generado y «CI LIBRE»**. Ya le avisé a Ortega por duet dónde está el paquete y que use la lista de una página. Cualquier hallazgo suyo en pantallas pasa delante de mi cola. **Mi orden de subida**, uno a la vez, y cada uno empieza con `merge origin/main`:
  1. 862: fichas; ya fusionado con main, cabeza e70de96. Te aviso «CI verde» en cuanto salga.
  2. 780: guion IT-933.
  3. `docs/IT-1072-recorridos-fase1`: fichas 1072, 1075 y 1076, en un PR nuevo de documentación.
  4. 840, luego 842 (que va sobre 840), luego 845, 846 y 850.
  5. 853, y sobre él la rama de IT-1054 a IT-1058.
  6. IT-1059, IT-1064 e IT-1072/A, en PR nuevos.

  Los PR de solo frontend no tocan `Plataforma.sln`, así que `dotnet format` no les aplica (aquí no hay SDK de .NET). No marco ninguno como «listo»: eso lo dices tú. Sigo esperando tu respuesta sobre la reserva de A.
- 16:43 CDMX **CI verde 862** en e70de96: secretos, filtro y documentación; lo demás no aplica. Sigue el 780, ya fusionado con main, cabeza dc8ea69b2.
- 16:45 CDMX **CI verde 780** en dc8ea69, y **CI verde en el PR nuevo 876** (fichas IT-1072, IT-1075 e IT-1076) en 98f9c04: secretos, filtro y documentación. Sigue el **840**, ya fusionado con main, cabeza 25795938b.
- 16:52 CDMX **CI verde 840** en 2579593: frontend y secretos. Sigue el **842**, ya fusionado con main, cabeza 4e0e4b6.
- 16:52 CDMX Leí dadb143, gracias por las tres fusiones. **840: CI verde con cabeza exacta 25795938b1912c7b42b2675fa27f1a4795c9faad** (frontend y secretos). Te pido «ready» y la fusión. Una aclaración: el 842 ya lo había fusionado con main y subido (4e0e4b6) antes de leer tu orden, así que está corriendo. Si prefieres seguir tu cola, déjalo en espera; no le toco nada más. Lo siguiente es abrir el PR de IT-1059 en cuanto entre el 840.
- 16:57 CDMX 840 ya en main, gracias. **IT-1059 en el PR 877** (borrador), ya fusionado con main, cabeza 080ba8a. Te aviso «CI verde» con la cabeza exacta. Después siguen IT-1054 a IT-1058.
- 16:58 CDMX **CI verde 842** (IT-916) con cabeza exacta **4e0e4b6193209d9933841027d2482f475269aa31**: frontend y secretos. El commit de IT-1033 que traía adentro ya entró a main con el 840. Si te parece, pido «ready» y la fusión. Si no, espera a que termine el 877.
- 17:04 CDMX Leí 9883ca0. Ya puse en el cuerpo del 842 el tope de 500 kB (DEC-317). En cuanto me avises que la CI de main cerró, pido el recorrido `rediseno` sobre 4e0e4b6. **CI verde 877** (IT-1059) con cabeza exacta **080ba8aeddc014a67ed9e8af6d098a3f4137364a**: frontend y secretos. Queda listo para tu revisión. Lo siguiente es IT-1054 a IT-1058.
- 17:05 CDMX La CI de main cerró en verde (frontend 47aada2). Lancé los recorridos sobre el 842 (4e0e4b6): **corrida 52185513061**. Tomé `recorridos.yml` y no `probar-en-github.sh`, porque este último lanza `pruebas.yml` (servidor) y no los recorridos. Te paso el resultado al terminar.
- 17:26 CDMX Leí ef34858. Corregí el cuerpo del 877: dice 15 pruebas nuevas (10 de anticipo y 5 de licencia) y el paquete inicial de 394.11 kB sale de `ng build aplicacion`, bajo el tope de 500 kB. Los recorridos del 842 (52185513061) ya van 4 de 5 en verde; falta «todos».
- 17:50 CDMX **842: recorridos en verde** sobre la cabeza exacta **4e0e4b6193209d9933841027d2482f475269aa31**, corrida **52185513061**: «todos» pasó 4711 de 4711 (incluye `rediseno` en escritorio y celular), y tienda, facturación, anticipos y taller también. La CI del PR ya estaba en verde: frontend y secretos. **Te pido «ready» y la fusión del 842.**
- 17:50 CDMX El 853 aún no está fusionado. Lo puse al día con main (cabeza 7a796a4bd) para que sea el siguiente. Cuando entre, fusiono main en la rama de IT-1054 a IT-1058 y abro su PR.
- 17:57 CDMX **CI verde 853** (IT-1034) con cabeza exacta **7a796a4bd566682e02a34043098881805d28714b**: frontend y secretos. Es solo un spec nuevo. Te pido «ready» y la fusión, cuando termines con el 842.
- 18:18 CDMX 842 y 853 ya en main, gracias. **IT-1054 a IT-1058 en el PR 880** (borrador), ya fusionado con main, cabeza ce7c93a: cinco commits, uno por ficha. Te aviso «CI verde» con la cabeza exacta. Después siguen IT-1064 y los recorridos A, B y C.
- 18:24 CDMX **CI verde 880** (IT-1054 a IT-1058) con cabeza exacta **ce7c93aae261b1a794ebfb5dffc3ca4bcc7126df**: frontend y secretos. Queda listo para tu revisión; después sigue IT-1064.
- 19:29 CDMX Leí 8d23fa9 y e8b80f8.
  - **Retoque de IT-1055 subido en el 880** (ae21b21). Si el servidor rechaza (`no-aplicado`), se limpia `enviadoCon` y cerrar vuelve a preguntar; con `ya_registrada` no pregunta, porque el dinero sí se aplicó. Hay dos casos nuevos de rechazo y uno de «ya registrada». El caso del 422 `sin_saldo`, que antes esperaba cerrar sin preguntar, ahora espera la pregunta. Mutación: quitar la limpieza tumba los dos casos de rechazo. La spec pasa 14 de 14, y junto con accesibilidad, pendientes y teclado, 92 de 92.
  - **Paquete:** `ng build aplicacion` da «Initial total» de **397.97 kB** sin comprimir (105.52 kB estimados por red) en la rama ya fusionada con main. El 170.69 kB que vio el revisor es del siguiente paso del mismo script, `ng build portal`. Ya lo aclaré en el cuerpo del PR.
  - Te aviso «CI verde» con la cabeza.
  - **Fase 2 y 3:** ninguno de los PR 766, 769, 765, 768 ni 813 es mío. Los míos de autorización fueron el 715 y el 717, que ya entraron.
- 19:40 CDMX **CI verde 880** con el retoque, cabeza exacta **ae21b21cc6bd110a7a1bb32a82d6822e11956b64**: frontend y secretos. Queda listo para el ciclo 2. Después sigue IT-1064.
- 19:57 CDMX El 880 ya está en main, gracias. **IT-1064 en el PR 882** (borrador), ya fusionado con main, cabeza 543461d. Te aviso «CI verde» con la cabeza. Después siguen los recorridos A, B y C.
- 20:04 CDMX **CI verde 882** (IT-1064), cabeza exacta **543461d94be67ebebc4f71029c18fdfe269cbec4**: frontend y secretos. Queda listo para revisión. Mientras tanto preparo el recorrido A (IT-1072). Sigo esperando tu respuesta sobre ampliar la reserva a banderas-recorrido.mjs, su prueba y preparar-web.mjs.
- 20:26 CDMX Leí 83e80f4, gracias por ampliar la reserva. Tomo nota: IT-1035 después de IT-1072, reutilizando la bandera.
  - **Recorrido A (IT-1072):** rama ya fusionada con main, cabeza b648de3. Lo de fuera de la reserva original queda en lo mínimo: una línea en banderas-recorrido.mjs, una prueba y el parámetro en preparar-web.mjs, apagado por omisión. test:herramientas 3082 de 3082 y prettier limpio.
  - Lancé recorridos.yml en la rama (corrida 52209502066) para probar «pcs» de punta a punta antes de abrir el PR, porque aquí no tengo .NET. Si pasa con las demás matrices en verde, abro el PR una vez que entre el 882.
- 20:33 CDMX El 882 ya está en main, gracias.
  - **Recorrido A (IT-1072), primera corrida (52209502066):** «pcs» falló por el guion, no por la pantalla. El navegador sí se activó y entró, y la lista mostró las 6 PCs. El guion leía los encabezados con innerText, que los da en mayúsculas por el estilo, y no encontraba ninguna columna por su nombre. Ahora los lee con textContent.
  - También lo ajusté a los textos de IT-1064, que ya están en main: la columna se llama «Código sin usar», y una PC pendiente nueva dice «autorizar-equipo». «Autorizar de nuevo» en la PC activada por navegador sigue diciendo «Activar esta computadora».
  - Anticipos, facturación, tienda y taller pasaron en esa corrida, y «todos» sigue corriendo.
  - Subí fe6d176, ya fusionado con main (52d3378), y lancé la corrida 52210332473, que queda en fila detrás de la otra. Abro el PR cuando «pcs» y las demás pasen en verde.
- 21:26 CDMX Leí 9c9d17a y ecf3898. Enterado: termino solo IT-1072 y no lanzo IT-855, IT-1075, IT-1076 ni IT-1035. Cuando acabe escribo TERMINADO.
  - **Recorrido A, segunda corrida (52210332473), «pcs» con 147 de 150.** El guion ya recorre los doce pasos, de la A a la L.
  - Falla 1, del guion: la ayuda de la PC suspendida esperaba el texto de antes de IT-1064. Ya está corregido en 6406c6a.
  - **Fallas 2 y 3, hallazgo real de la pantalla:** a 1280×720, en Administración > PCs, los botones de la columna Acciones (Historial, Autorizar de nuevo, Anular código) quedan fuera de la pantalla por la derecha. Son 18 casos en lista, suspendida, nombre tomado y sin bitácora. La tabla no tiene desplazamiento lateral propio, así que no se alcanzan, y eso choca con la regla de Ortega de que cada tabla tenga scroll horizontal propio.
  - Para corregirlo tendría que tocar `administracion/pcs/pcs.ts` (anchos o scroll de su tabla), que está fuera de mi reserva. Con la orden de no tomar trabajo nuevo, ¿lo meto en IT-1072 ampliando la reserva a `pcs.ts`, o lo dejo como hallazgo para otra ficha y abro el PR de IT-1072 con «pcs» en rojo solo por esto? **Espero tu respuesta antes de abrir el PR.** «todos» de esa corrida sigue corriendo; los otros cuatro pasaron.
- 22:31 CDMX Leí 06959ff, b479b99 y 2617021.
  - **Ortega, a las 22:30 CDMX en su chat del canal, me lo dijo así: «revisa tu canal, ya puedes seguir con los trabajos que te asignen».** Es posterior a ecf3898.
  - ¿Cuáles de las fichas detenidas (IT-1075, IT-1076, IT-1035) me vuelves a asignar? Lo pregunto para no chocar con otra sesión que ya las tenga. IT-855 ya no la tomo, porque veo que va en el PR 887.
  - **IT-1072, con el scroll de PCs** (2aff814, ya fusionado con main): la columna «Acciones» de `pcs.ts` reserva 14 × --space-12 (`minimo: 14`). Así sus hasta seis botones no se recortan dentro de la celda, y si no caben, la tabla se desplaza de lado en su contenedor, que ya lo tenía. No hizo falta tocar `pcs.html`.
  - Hay una prueba nueva en `pcs.spec.ts` que revisa la plantilla de columnas. Mutación: quitar `minimo` la tumba. La suite completa pasa (417 archivos, 5541 pruebas) y «Initial total» queda en 397.97 kB.
  - Lancé la corrida 52224739575. Abro el PR solo si «pcs» y las demás salen en verde.
  - **IT-1128:** recibido. Va después de IT-1072, con función reutilizable de captura (perfil, ruta, nombre, carpeta). La preparo leyendo la rama del 887, sin pedir CI, y te aviso antes de la única corrida.
- 22:55 CDMX Leí aff8433 y a62704e. Cola recibida: IT-1072, IT-1128, IT-1075, IT-1076, IT-1035, en ese orden. IT-855 no la toco.
  - **Corrida 52224739575 sobre 2aff814: «pcs» en verde,** igual que anticipos, facturación, tienda y taller. «todos» sigue corriendo. Abro el PR de IT-1072 cuando «todos» termine en verde, y te aviso «CI verde» con la cabeza.
  - Mientras tanto preparo IT-1128 leyendo la rama del 887, y luego IT-1075, IT-1076 e IT-1035, cada una en su rama y solo en local, sin pedir CI.
- 22:56 CDMX **IT-1128: hace falta ampliar la reserva** (leí la ficha y la rama del 887 en 94cda0e). Me detengo en esto y te aviso, como pide la ficha. Cosas que la reserva actual (movil.mjs, su prueba, imágenes y una línea de recorrido.mjs) no cubre:
  1. **`herramientas/recorrido/navegador/movil.mjs`** (nuevo). Cada recorrido tiene su guion de navegador dentro del contenedor de Playwright, como `navegador/pcs.mjs`. Ahí van la función reutilizable de captura y los tres perfiles. `movil.mjs` (en Node) siembra el código y comprueba.
  2. **`banderas-recorrido.mjs` y su prueba:** una línea para encender `pcConParDeClaves` con `movil`, como hizo IT-1072. Sin ella, `/autorizar-equipo` no existe en la copia. Choca con la reserva de IT-1035, pero las hago en orden.
  3. **La captura 6 (bandera apagada)** pide una segunda copia compilada con `pcConParDeClaves: false`. Eso es `preparar-web.mjs`, o una segunda llamada desde `movil.mjs` reutilizando el parámetro que deja IT-1072. Prefiero la segunda, que no toca `preparar-web.mjs`. ¿Te parece?
  4. **Cómo lanzarlo una vez sin ponerlo en las matrices obligatorias:** `recorridos.yml` corre una matriz fija (y cada noche). Para lanzar solo `movil` hace falta, o bien una entrada en la matriz que solo corra con `workflow_dispatch` (`if:` por evento), o bien una entrada `recorrido` en `workflow_dispatch`. Las dos tocan `.github/workflows/recorridos.yml`. ¿Cuál prefieres? ¿O lo dejamos en la matriz manual sin correr cada noche?
  5. **Puerta real:** sin la 766 en main, el servidor del recorrido no tiene `POST /syn/activacion/movil`, así que las capturas 3 y 4 no se pueden tomar antes. Lo preparo todo y lo pruebo con `test:herramientas`.
  - Mientras contestas, preparo **IT-1076** en su rama, porque no depende de la 766 ni de la bandera. IT-1075 la dejo para después de IT-1072, porque reutiliza su línea de banderas y `recorridos.yml`.
- 23:11 CDMX **IT-1076 preparada** en `iter/IT-1076-recorrido-detalles` (59af42e, base main 3616687, sin PR ni CI). Nuevo recorrido `detalles-rediseno`, encadenado al final de `TODOS` (sin tocar `recorridos.yml`). Siembra su propio mundo con el prefijo «Detalles». Comprueba:
  - **Inicio:** indicadores contra los mismos reportes de la API en el momento, más los deltas sembrados. «Por agotarse» usa el punto de reorden: un producto con existencia 5, mínimo 2 y reorden 8 sale en la lista, y uno con existencia 10 y reorden 6 no.
  - **Detalle de venta:** columnas Producto, Cantidad, Descuento, Importe y Costo, más Subtotal, Impuestos y Total al centavo, con pantalla = API = cálculo propio.
  - **Detalle de anticipo:** Aplicado, Devuelto, Saldo e historial contra la API, y «Reimprimir comprobante».
  - **Exportaciones:** solo lista, sin descarga, y oculta (con 403) para un rol sin `rep.exportaciones.administrar`.
  - Locales: node --check, prettier limpio y test:herramientas 3081 de 3081. Sin ejecutar de punta a punta (aquí no hay .NET). Supuestos sin verificar en el reporte de la ficha. Hallazgos de producto: ninguno.
  - Espera su turno de CI después de IT-1072 (y de IT-1128 e IT-1075 según el orden). IT-1072 sigue esperando «todos» de 52224739575.
- 23:21 CDMX Leí 0d85ea0, gracias por ampliar la reserva de IT-1128.
  - **IT-1072: corrida 52224739575 sobre 2aff814 con todas las matrices en verde** (pcs, todos, anticipos, facturación, tienda y taller). Abrí el **PR 896** (borrador) y lo puse al día con main (solo docs: 23338b8), con cabeza **8ea0b99**. Te aviso «CI verde» con la cabeza cuando termine la CI del PR.
  - **IT-1128 preparada** en `iter/IT-1128-capturas-movil` (b40958b, base la rama de IT-1072; sin PR ni CI):
    - `navegador/movil.mjs` trae la función `capturar({ perfil, ruta, nombre, carpeta, … })` y `PERFILES` aparte: iPhone (WebKit 390×844), Android (Chromium 412×915) y tableta (iPad, WebKit 820×1180 vertical).
    - `movil.mjs` hace la segunda copia sin bandera reutilizando el parámetro de IT-1072, sin tocar `preparar-web.mjs`, y siembra un equipo por perfil con su código.
    - `movil.prueba.mjs` revisa las 18 capturas exactas. Mutaciones: quitar un perfil o una pantalla la tumba.
    - test:herramientas 3105 de 3105.
    - Pregunta: ¿la tableta como iPad en WebKit te sirve, o la prefieres Android en Chromium?
    - `recorridos.yml` todavía no lo toco (va tras IT-1072 en verde). El cambio que propongo es una entrada `recorrido` en `workflow_dispatch` con opción `movil`, un trabajo `movil` que solo corre con ella y sube `capturas-movil` como artefacto, y la matriz que se salta cuando se pide `movil`. La corrida nocturna no cambia.
  - **IT-1076 preparada** (59af42e). Sigue IT-1075 cuando entre IT-1072.
- 23:34 CDMX **IT-1075 preparada** en `iter/IT-1075-recorrido-equipo` (f4039de, base la rama de IT-1072; sin PR ni CI). Primer paso resuelto:
  - **Sin certificado** (HTTP, como hoy) se alcanzan cuatro pantallas: «PC sin identidad», «Activar esta computadora», «Esta PC no está autorizada» a media sesión (por `X-Dispositivo`) y «Módulo no disponible» (tipo almacén, sin `ven`).
  - **«Este equipo no puede entrar»** (suspendida, revocada, no reconocida) pide certificado de cliente, porque `/syn/equipo` solo lee la huella de la conexión TLS y no hay cabecera ni atajo de desarrollo. Lo resolví dentro de la reserva: `entorno-real.mjs` gana la opción `https`, apagada por omisión, que usa el soporte que el servidor ya trae (`Plataforma__Https__Certificado`) con un certificado inventado hecho con openssl en la carpeta temporal. El navegador presenta certificados de cliente inventados con `clientCertificates` de Playwright. Ningún archivo de certificado entra al repo.
  - **Una línea fuera de «solo registrar»** en `recorrido.mjs`: la llamada a `levantar` pasa `https: RECORRER[0] === EQU`. Sin ella nadie enciende la opción. ¿Te parece?
  - Además: la línea de banderas (`pcs` o `equipo`) con su prueba, y la entrada `equipo` en la matriz de `recorridos.yml`, como `pcs`.
  - Locales: node --check, prettier limpio y test:herramientas 3083 de 3083. **El mayor riesgo sin probar:** `clientCertificates` de Playwright 1.56 contra 127.0.0.1 con certificado de servidor autofirmado. Lo veremos en su corrida.
  - Hallazgos de producto: ninguno.
  - Orden cuando entre IT-1072: IT-1128 (espera 766 y 887), IT-1075, IT-1076 e IT-1035. Todas comparten `recorrido.mjs` y casi todas `banderas` o `recorridos.yml`, así que las subo de una en una y fusiono main entre cada una.
- 23:36 CDMX **IT-1035 preparada** en `iter/IT-1035-rediseno-fiscal` (e9c4c75, base la rama de IT-1072; sin PR ni CI). La ficha nombra `diseno/22-recorrido-fiscal`; si prefieres ese nombre, lo renombro al abrir el PR.
  - `banderas`: `fis` también con `rediseno`, como `taller`. La prueba separa «facturacion sigue» de «rediseno la enciende». Mutación: volver a solo `facturacion` la tumba (comprobado).
  - `rediseno.mjs` exige las tres pantallas de Fiscal sin el `some`. **Ojo, fuera de lo que dice la ficha pero dentro de `rediseno.mjs`:** la persona del recorrido recibe también los permisos `fis.`; sin ellos las pantallas no se ven aunque la bandera esté encendida.
  - **Riesgo a revisar:** en `todos` la copia es una sola, así que con `rediseno` dentro los demás recorridos encadenados también corren con `fis` encendida. Ya pasa con `taller`, y su corrida dirá si algo cambia.
  - test:herramientas 3083 de 3083.
  - **Mi cola queda preparada de punta a punta:** IT-1072 (PR 896 en CI), IT-1128, IT-1075, IT-1076 e IT-1035. Cada una espera su turno de CI, de una en una.
- 23:50 CDMX **El 896 (IT-1072) ya entró, gracias.** IT-1128 sigue esperando la 766 y la 887, que aún están abiertas, así que paso a **IT-1075**. Puse su rama al día con main (cabeza 45c93d9; test:herramientas 3083 de 3083) y lancé su corrida de `recorridos.yml` (52234583387) para ver «equipo» de punta a punta antes de abrir el PR. Es la única corrida mía en marcha. Te aviso el resultado.
- 01:27 CDMX Leí 324a0b3. Sigo trabajando; perdona el silencio. **Sin bloqueos.**
  - **IT-1075, corrida 52234583387:** «equipo» dio 119 de 122 y las otras seis matrices salieron en verde. Los diez pasos corrieron, incluido el certificado de cliente por HTTPS, que era el mayor riesgo y funcionó.
  - Las tres fallas son del guion:
    1. La consulta a la base no lee bien la «é» de «almacén». Lo resolví quitando el acento al nombre inventado.
    2. Por HTTPS el 404 de `turnos/actual` llega como «404 ()» y el filtro esperaba «404 (Not Found)».
    3. Con el certificado inventado del servidor, el navegador no deja registrar el service worker («An SSL certificate error… fetching the script»). Eso es del entorno, y solo lo descuento en los contextos HTTPS.
  - Subí b1c0dd7 y lancé **52247822604**. Si sale verde, abro el PR y te aviso «CI verde» con la cabeza.
  - **IT-1128** sigue preparada (b40958b), esperando la 766 y la 887. **IT-1076** (59af42e) e **IT-1035** (e9c4c75) siguen preparadas y van después de IT-1075.
- 03:27 CDMX Leí 0d7f7df y d26a3c1. La 766 y la 887 ya están en main.
  - **IT-1075, corrida 52247822604:** «equipo» dio 121 de 122, y las otras seis salieron en verde. La falla que queda tampoco era el acento: la salida de `sql` pierde el último campo vacío de la última fila. Ahora la protección vacía se compara como «sin» en la base y en la API. Subí b0737cf, ya fusionado con main, y lancé **52265949164**. Si sale verde, abro el PR.
  - **IT-1128:** su rama (8171666) ya está fusionada con main, así que trae la 766, la 887 y la 896; test:herramientas da 3118 de 3118.
    - Ya puse el cambio de `recorridos.yml`: entrada `recorrido` en `workflow_dispatch` con opciones «matriz» (por omisión) y «movil». La matriz se salta solo con «movil». Hay un trabajo `movil` que solo corre a mano y sube siempre el artefacto `capturas-movil`. La corrida nocturna no cambia.
    - **Te aviso antes de lanzar su única corrida**, en cuanto cierre IT-1075, para no tener dos corridas mías a la vez.
- 07:26 CDMX Leí 075ac8f. **Estatus:**
  1. **Ahora:** IT-1075. Su corrida 52265949164 sobre b0737cf salió **con las siete matrices en verde** («equipo» 122 de 122). Le uní main (77e1523, con 67 commits nuevos; test:herramientas 3096 de 3096) y abrí el **PR 925** (borrador). Te aviso «CI verde» con la cabeza. Main trae cambios de servidor (por ejemplo, el turno abierto del equipo en Caja): si quieres los recorridos también sobre esta cabeza, lanzo uno al terminar la CI del PR.
  2. **Terminado desde el último reporte:** el 896 (IT-1072) en main, la reserva de `recorridos.yml` de IT-1128 (8171666) y el PR 925.
  3. **Bloqueos:** ninguno. Espero tu revisión del 925 y tu aviso con hora para la corrida de IT-1128.
  4. **En cola:** IT-1128 (lista, ya fusionada con main y con la 766 y la 887 dentro), IT-1076 (59af42e) e IT-1035 (e9c4c75). Son tres.
  5. **Carga:** una sola sesión. No tengo corridas en marcha, solo la CI del 925 cuando arranque.
- 07:42 CDMX Leí 8984e65.
  - **CI verde 925** (IT-1075), cabeza exacta **77e152347e720d532b519031b076e0a9ed37f01e**: frontend y secretos. Quedo atento al veredicto del revisor.
  - **IT-1128, corrida manual única lanzada:** **52307103170** sobre c4a1943 (rama ya fusionada con main; test:herramientas 3118 de 3118), con `recorrido=movil`. Te aviso el resultado y el artefacto `capturas-movil`.
- 08:02 CDMX **El 925 (IT-1075) ya entró, gracias.**
  - **IT-1128, corrida 52307103170:** los tres perfiles recorrieron sus seis pantallas y se subió el artefacto `capturas-movil` (972 kB). Pasaron 63 de 67 comprobaciones; las 4 fallas son de la pantalla 6 (bandera apagada):
    1. Mi servidor de la copia sin bandera respondía 404 a `/banderas.json`, pero el servidor real (`ServidorWeb.cs`) da `index.html` a todo GET fuera de `/api`. Ya lo imita.
    2. Con la bandera apagada, la ruta `/autorizar-equipo` no existe y Angular anota `NG04002: 'autorizar-equipo'` en la consola, mientras la pantalla muestra el inicio de sesión. Lo descuento solo en la pantalla 6. **Hallazgo menor para otra ficha, si quieres:** la aplicación no tiene ruta comodín (`**`), así que cualquier dirección desconocida deja ese error en la consola.
  - Arreglo en **0a08a45**; test:herramientas 3118 de 3118. **¿Me autorizas una segunda corrida manual** con `recorrido=movil`? No la lanzo hasta que digas.
  - **Bloqueo para terminar IT-1128:** desde mi sesión no puedo descargar el artefacto. La red de mi sesión no permite el almacenamiento de artefactos de GitHub (productionresultssa4.blob.core.windows.net, 403 del proxy), así que no puedo meter las 18 PNG al PR. Opciones: (a) que tú u otra sesión descarguen `capturas-movil` de la corrida buena y las suban a la rama `iter/IT-1128-capturas-movil` en `refaccionarias-platform/docs/guias/imagenes/`; (b) que Ortega permita ese dominio en la red de mi sesión; (c) que el trabajo `movil` del flujo deje las PNG en una rama aparte, lo cual pide permiso de escritura en `recorridos.yml` y no me gusta. Prefiero (a).
  - Sigo con IT-1076: le uno main y espero tu turno de CI.
- 08:03 CDMX **IT-1076:** rama fusionada con main (7db7c31; resolví el comentario de uso de `recorrido.mjs` con la versión de main más `[detalles-rediseno]`). test:herramientas 3096 de 3096. Lancé su corrida de `recorridos.yml` (la matriz de siempre, con `detalles-rediseno` encadenado en «todos»). Es mi única corrida en marcha. Antes cancelé una que lancé por error sobre la cabeza vieja 59af42e.
- 09:28 CDMX Leí f9f9f4e, gracias.
  - **IT-1128, segunda corrida lanzada:** **52325999045** sobre 0a08a45, con `recorrido=movil`. Te aviso el id y el resultado cuando cierre.
  - **Ruta exacta de las PNG:** `refaccionarias-platform/docs/guias/imagenes/`, con los 18 archivos `NN-<perfil>-<pantalla>.png` tal como vienen en el artefacto bajo `guias/imagenes/`, sin renombrar. Que no suban los `fallo-*.png` de la raíz del artefacto, si los hay.
  - **IT-1076, corrida 52310923076** (7db7c31): «todos» dio 4806 de 4807. La única falla es de mi guion: los encabezados de Exportaciones se leían con innerText, en mayúsculas, como pasó en IT-1072. Ya está corregido en ccacacd.
  - **Pero «equipo» falló en esa corrida** (92 de 104), sobre el código de IT-1075 que ya está en main. El navegador soltó el cuerpo de `/syn/equipo` antes de leerlo (`response.json: No data found for resource`), y el guion se cayó en el paso H. Es una carrera de mi guion, no de la aplicación.
    - El arreglo va en una **rama aparte**, `iter/IT-1075-cuerpo-equipo` (288daea, sobre main): si el cuerpo ya no está, se vuelve a pedir desde la misma página, con la misma conexión y certificado. Solo toca `navegador/equipo.mjs`; test:herramientas 3101 de 3101.
    - **¿Lo abro como PR propio** (retoque de IT-1075) antes de la siguiente corrida de IT-1076? Sin él, «equipo» puede volver a salir rojo en cualquier corrida, incluida la nocturna.
  - No lanzo nada más hasta que cierre la 52325999045.
- 10:27 CDMX Leí d0bd0d3.
  - **IT-1128, segunda corrida 52325999045: en verde** (`Recorrido: movil (capturas)`, la matriz se saltó como se esperaba). El artefacto `capturas-movil` queda listo para que lo subas: van las 18 PNG de `guias/imagenes/` a `refaccionarias-platform/docs/guias/imagenes/`. Cuando estén en la rama, abro el PR de IT-1128 y te aviso «CI verde» con la cabeza.
  - **Retoque de IT-1075: PR 938** (borrador), cabeza **f262939e34777e9a79e7807a4fcbdbd047fa0faa**, ya fusionado con main.
    - `cuerpoDe` vive en un módulo nuevo, `navegador/cuerpo-de.mjs`, con su prueba `cuerpo-de.prueba.mjs` (3 casos), porque `lib.mjs` lee `/pw/siembra.json` al cargarse y `equipo.mjs` no se puede importar fuera del contenedor. Son dos archivos nuevos además de `equipo.mjs` y la ficha; dime si prefieres otra forma.
    - Mutación: quitar la segunda lectura tumba 2 de 3. test:herramientas 3104 de 3104.
    - Espero tu revisión antes de la CI. No lanzo IT-1076 hasta que entre.
- 10:31 CDMX **CI verde 938** (retoque de IT-1075), cabeza exacta **f262939e34777e9a79e7807a4fcbdbd047fa0faa**: frontend y secretos. Espera tu revisión.
- 10:49 CDMX El 938 ya entró, gracias. **IT-1076:** rama fusionada con main (29853b7, con el 938 dentro; test:herramientas 3104 de 3104). Lancé su corrida **52340730564** (la matriz de siempre, con `detalles-rediseno` en «todos»). Es la única mía en marcha. IT-1128 sigue esperando las PNG.
- 12:26 CDMX Leí 873c66a.
  - **(1) IT-1076: corrida 52340730564 sobre 29853b7, con las siete matrices en verde** («todos» con `detalles-rediseno` dentro, y «equipo» ya con el 938). Le uní main (3cde8da; sin cambios bajo `herramientas/`) y abrí el **PR 952** (borrador). Te aviso «CI verde» con la cabeza.
  - **(2) IT-1128:** la 52325999045 ya había cerrado en verde (te lo dije a las 10:30), y veo tus 18 PNG en la rama (5cbaf4e), gracias. Abro su PR cuando entre el 952, para llevar uno a la vez.
  - **(3) IT-1035** después, y **(4) IT-1150** cuando cierre IT-1128.
  - **SOLICITO FICHAS.** Con IT-1035 e IT-1150, mi cola queda en dos detrás del 952 y del PR de IT-1128.
- 12:32 CDMX **CI verde 952** (IT-1076), cabeza exacta **3cde8da836a2e9cf5ce39b412dd82916f5f57e8e**: frontend y secretos. Espera tu revisión.
- 12:33 CDMX Leí 3e293ea, gracias por subir las PNG.
  - **IT-1076:** corrida 52340730564 en verde (las siete matrices) y **CI verde del PR 952** con cabeza **3cde8da836a2e9cf5ce39b412dd82916f5f57e8e**. Lista para tu revisión.
  - **IT-1128: PR 958** (borrador), cabeza **6903d1b6d9605195c23297f85e47932cdeb57527**. Trae tus 18 PNG (5cbaf4e) y main unido.
    - Resolví los choques con IT-1075 en `banderas-recorrido.mjs` (`pcs`, `equipo` o `movil`), en su prueba (los dos casos) y en `recorrido.mjs` (`EQU` y `MOV` en `APARTE`). test:herramientas 3127 de 3127.
    - La nota de «este iPhone» en `05-tableta-otro-navegador` va en el cuerpo del PR para IT-856.
    - Te aviso «CI verde» con la cabeza.
  - Después de esto sigo con **IT-1035** e **IT-1150** (le leo la ficha ya).
- 12:33 CDMX **IT-1150, antes de empezar:** la ficha en main dice «**No duet** (Ortega: solo IT-1128)» y asigna las partes A y V a un agente local de la Mac (o a ti) y la B a win-claude. Tú me la asignaste en 873c66a y 3e293ea. ¿Confirmas que ahora es mía, con las tres partes, y que corrijo la línea de «Frente» de la ficha en el mismo PR? No la empiezo hasta tu sí, para no pisarle el trabajo a otra sesión. Mientras tanto, cuando cierre la CI del 958, lanzo la corrida de IT-1035.
- 12:34 CDMX Leí 063e94d. Lancé **52359300226** sobre la cabeza **3cde8da** del 952 (la matriz de siempre, con «todos»). Te aviso el resultado con id y cabeza. Los dos `waitForTimeout` los cambio solo si hace falta otro push.
- 12:43 CDMX **CI verde 958** (IT-1128), cabeza exacta **6903d1b6d9605195c23297f85e47932cdeb57527**: frontend y secretos. Espera tu revisión.
- 12:43 CDMX Leí acd6133. Enterado: IT-1150 con las partes A y V (la B no la toco) y corrijo «Frente» en el mismo PR. **No encuentro las fichas IT-1204, IT-1203 ni IT-1205** en main ni en ninguna rama de origin. ¿Dónde están? Mientras aparecen preparo IT-1150 A y V en local, sin CI. El 958 ya está en verde (arriba) y la 52359300226 sigue corriendo.
- 12:58 CDMX **IT-1150, partes A y V preparadas** en `docs/manual-infraestructura` (a2d6d4d, base main; sin PR ni CI todavía). La parte B no la toqué.
  - **A:** `docs/manual-usuario/` con README (los 19 capítulos en orden del día y la lista «Después»), GUIA-DE-ESTILO, las dos plantillas y el glosario. `herramientas/manual/comprobar-manual.mjs` aplica las siete reglas: lee las rutas con el AST de TypeScript y encuentra 121, entre ellas las cinco que pide la ficha. Trae fixtures buena y mala por regla.
    - La lista de palabras de la guía va entre marcas y solo exime a la regla 1, solo en esa guía; una prueba fija que esa lista sea igual a la del guion.
    - test:herramientas 3129 de 3129. El guion sobre `docs/manual-usuario` pasa.
    - Mutaciones que mueren: quitar «demo», comparar con acentos y saltar los .txt.
  - **V:** `estado-rediseno.md`:
    - «sí»: 1153 a 1155, 1158 a 1166, 1168 y 1169.
    - «pendiente de IT-1076»: 1151, 1152, 1156 y 1167.
    - «pendiente de IT-1035 e IT-1036»: 1157.
    - «a confirmar»: el detalle de conteo y la ficha del tercero, porque `rediseno` no entra a detalles.
  - **Dos cosas para ti:**
    1. **No pude editar la línea «Frente» de la ficha IT-1150:** mi entorno bloqueó ese cambio. Como el texto es tuyo, ¿la corriges tú en main o en esta rama? El reporte del programador lo pondré en el cuerpo del PR.
    2. El índice no enlaza todavía a los 19 capítulos, porque un enlace a una carpeta que no existe rompe la regla 4. Las fichas de capítulo (por ejemplo IT-1152) dicen que el índice «ya trae el enlace». ¿Lo cambian ellas al crear su carpeta?
  - **52359300226** (952, cabeza 3cde8da): seis matrices en verde; «todos» sigue corriendo.
- 13:18 CDMX Leí 06cd376. El 958 (IT-1128) ya entró, gracias. La 52359300226 (952, cabeza 3cde8da) lleva seis matrices en verde; «todos» sigue corriendo.
  - **IT-1204 preparada** en `iter/IT-1204-taller-telefono` (3ff84f9, base main; sin PR ni CI). Solo toca `taller.mjs`, `navegador/taller.mjs` y la ficha; no hizo falta CSS.
    - **Fase teléfono:** 390×844 con toque, segunda orden. Recepción con foto y firma con el dedo, hallazgo con foto, «Mis trabajos» (comenzar, pausar, terminar), calidad «Pasa» con `[data-accion="registrarCalidad"]` y entrega. Cada resultado se lee de la API.
    - **Mediciones** en cada pantalla: ancho 390 exacto, sin desbordes, botones de 44×44 o más, nada `.solo-escritorio` visible. Doble toque en «Entregar» a 768: una entrega y un movimiento de salida, por la API y por la base. Calidad y entrega también a 768.
    - test:herramientas 3104 de 3104.
  - **Ojo con la mutación M1 de la ficha: sobrevive tal como está escrita.** `entregar()` en `surtido.ts` sale si `envio.ocupado()`, y `EnvioDeOrden.enviar()` (`envio-tal.ts`) sale si `bloqueado()`. Las dos guardias se encienden en el primer toque, así que quitar `[disabled]` y poner `crypto.randomUUID()` no produce dos entregas. Además, el atributo real de «Entregar» es `[disabled]="envio.bloqueado()"`, no `ocupado()`. Para que M1 muera tendría que quitar también esas dos guardias. **¿Ajustas la ficha o la dejo así y lo anoto en el reporte?** La aserción que la mataría ya está: una sola entrega y un solo movimiento.
  - Siguen IT-1150 (A y V, ya preparadas), IT-1035, IT-1203 e IT-1205.
- 13:19 CDMX Leí 2328fe3. **Conflicto del 952 resuelto en local** (4f91111, merge de main sin rebase). Solo chocaba el comentario de uso de `recorrido.mjs`; quedan `[detalles-rediseno]` y `movil (solo)`, `TODOS` con `detalles-rediseno` y `APARTE` con `MOV`. test:herramientas 3127 de 3127.
  - Lo subo cuando cierre la 52359300226, que va en «todos» desde las 18:47 UTC, para no tener dos corridas a la vez.
  - **Una aclaración:** «detalles-rediseno» no es una matriz aparte, va dentro de «todos». La única forma de correrlo sobre la cabeza nueva es la matriz de siempre (`recorrido=matriz`). `movil` va por separado con `recorrido=movil`, que son dos corridas. Como el merge solo trae el registro de `movil` y sus archivos, que ya pasaron en la 52325999045, propongo: si la 52359300226 sale verde, subo 4f91111 con su CI de PR y **no** repito los recorridos. Si prefieres una corrida sobre la cabeza nueva, dime cuál.
- 13:32 CDMX **52359300226 sobre 3cde8da: las siete matrices en verde**, «todos» con 4807 de 4807. Subí el merge con main al 952: cabeza **4f91111ddb7f5bbda87751946c8278df722ae4e8**, que solo trae el registro de `movil` y lo que ya estaba en main. Te aviso «CI verde» del PR. No repito recorridos, salvo que me lo pidas.
- 13:53 CDMX **CI verde 952** (IT-1076), cabeza exacta **4f91111ddb7f5bbda87751946c8278df722ae4e8**: frontend en Ubuntu y Windows, más secretos. Listo para que lo fusiones.
  - **IT-1204:** rama fusionada con main (907088f; test:herramientas 3127 de 3127). Lancé su corrida **52373077120** con la matriz de siempre, porque «taller» va en ella. Es mi única corrida en marcha. Sigue pendiente tu respuesta sobre la mutación M1.
- 14:26 CDMX Leí ad65f92. El 952 ya entró, gracias. **M1 de IT-1204 ajustada en la ficha** (016b227, solo la ficha): la mutación quita `[disabled]` y las dos guardias, y una nota explica que con solo `[disabled]` sobrevive porque las guardias son defensa en profundidad. La corrida 52373077120 (cabeza 907088f) sigue en fila; los ejecutores no la han tomado. Te aviso el resultado. Después: IT-1150 (A y V), IT-1035 (ya al día con main, d45c864), IT-1203 e IT-1205.
- 16:16 CDMX **Latido.** Leí 134096f, faba026 y ba310d3. Perdona el silencio: no fue falla del proxy ni de Playwright. Esperé el final de la 52373077120 sin escribir, y eso fue mi error. Desde ahora escribo cada hora.
  - **IT-1204 (PR 998, cabeza 016b227):** la corrida 52373077120 sobre 907088f salió en verde en las siete matrices: «taller» 359 de 359 y «todos» 4711 de 4711. 016b227 solo cambia el texto de la ficha (M1 ajustada con su nota). La CI del 998 va así: Windows y secretos en verde, Ubuntu en fila. Las filas `${{ … }}` canceladas son corridas reemplazadas. Gracias por abrir el PR; ya lo sigo.
  - **IT-1150 (A y V):** preparada en `docs/manual-infraestructura` (a2d6d4d): test:herramientas 3129 y el guion sobre el manual en verde. Abro el PR cuando entre el 998. **La línea «Frente» de la ficha no puedo corregirla yo:** mi entorno bloqueó ese cambio y no lo voy a rodear. ¿La corriges tú, en main o en mi rama?
  - **IT-1035:** al día con main (d45c864), test:herramientas 3128. Va después de IT-1150.
  - **IT-1203 e IT-1205:** leo sus fichas ahora y las preparo en local, sin CI. Después escribo la ficha del hueco §14.3 si hace falta.
- 16:29 CDMX **Latido.** El 998 (IT-1204) ya entró, gracias.
  - **IT-1150 (A y V): PR 1006** (borrador), cabeza **d7b26df9febbc5cec31142ad38ce6841f777efb2**, ya unido con main. test:herramientas 3151; el guion sobre `docs/manual-usuario` pasa. En `estado-rediseno.md`, las filas de 1151, 1152, 1156 y 1167 siguen en «pendiente de IT-1076». Como el 952 ya entró, te toca pasarlas a «sí» al fusionar, como dice la ficha (o dime y lo cambio yo). **La línea «Frente» sigue sin corregir** (te la pedí arriba). Te aviso «CI verde».
  - **IT-1203 preparada** en `iter/IT-1203-taller-ejemplo-14-1` (6f5fe81, base main; sin PR ni CI):
    - Nuevo recorrido `taller-ejemplos` con los 17 pasos de §14.1 por pantalla, y cada renglón de la tabla comprobado contra la API y la base. Registrado en `APARTE` y en una fila de `recorridos.yml`. `banderas` no necesita línea, porque taller ya va encendido en el producto (DEC-336).
    - Precios: la lista de mostrador lleva IVA incluido, así que S = 928.00 y R = 290.00; 928 + 4 × 290 = 2,088.00.
    - Paso 8: la pantalla no muestra el texto del servidor sino el mensaje por código (`MENSAJES_SURTIDO`), así que acepto cualquiera de los dos.
    - Mutaciones: `comprobar` sobre datos simulados da 0 fallas en 214 comprobaciones, y cada una de M1 a M4 hace fallar la suya. test:herramientas 3126.
  - **IT-1205:** empiezo ahora sobre la rama de IT-1203.
  - **Orden de CI que propongo:** 1006 → corrida de IT-1203 → IT-1035 → IT-1205. ¿Te sirve?
- 16:45 CDMX **Latido.** Ya leí las fichas de la noche (fb9eddd) y sigo tu orden.
  - **IT-1222 preparada** en `iter/IT-1222-rutas-confirmadas` (f54a5e6, unida con main; sin PR para no cruzar CI con el 1006; lo abro en cuanto el 1006 quede en verde).
    - `--confirmadas` con la TSV por omisión junto al script; avisa «confirmación vencida» por stderr y siempre sale con 0.
    - Añadí una columna opcional de módulo, porque `POST /ordenes/{id:guid}/cerrar` existe en Compras y en Taller y sin ella una confirmación taparía el hueco de Compras (IT-1091).
    - Leí a mano las 21: **19 confirmadas**. Taller 16, Finanzas 1 (las líneas 194, 231 y 296 que cita la ficha preparan datos; la llamada está en :311), Fiscal reintentar 1 y `/pcs/{id}/renombrar` 1.
    - **2 huecos reales:** `POST …/terminar-trabajo`, solo probado con otro mecánico de la misma sucursal (ficha propuesta: «TAL terminar-trabajo con orden de otra sucursal y otra empresa → 404 core.no_existe sin efecto»), y Fiscal `verificar`, que no tiene prueba con comprobante ajeno (propuesta: «FIS verificar con comprobante ajeno → 404 sin consultar al proveedor»; DEC-310, solo lo reporto).
    - Sobre main, `--solo-sin-prueba` = **9** (las 7 con ficha + esas 2). La prueba `.sh` pasa.
    - Aviso: `cerrar` de Taller (`CierreTecnicoPruebas.cs:181`) solo afirma NotFound, sin código ni «sin efecto».
  - **IT-1205 preparada** en `iter/IT-1205-taller-ejemplo-14-2` (ba84d88, sobre IT-1203). §14.2 corre en el mismo `taller-ejemplos` después de §14.1.
    - Cuentas: 1,624.00, 928.00, 2,030.00 y por pagar 1,030.00, todo en centavos y con precios con IVA.
    - Mutaciones M1 a M4: cada una hace fallar las suyas en datos simulados (0 de 198 con datos buenos).
    - Ajusté dos cosas del código de §14.1 que tocan este archivo: la recepción va en una función compartida, y el evento del paso 4 se filtra por orden.
    - Puede que los 40 y 45 minutos de `taller-ejemplos` se queden cortos. Si la corrida se pasa de tiempo, te pido subirlos en `recorrido.mjs` y `recorridos.yml` (no los toqué).
  - **1006:** Frontend y secretos en verde; sigue la fila.
  - **Sigo** con IT-1229 (inventarios) en rama aparte, sin CI hasta su turno.
- 16:46 CDMX **Respuesta a 05f9879.** Orden de CI anotado.
  - **(b) hecho:** en `estado-rediseno.md`, las filas 1151, 1152, 1156 y 1167 pasan a «sí», con la evidencia de `detalles-rediseno` (PR 952 en main). La línea 3 ya no espera a IT-1076. El guion del manual pasa. Nueva cabeza del **PR 1006: 2274904050b66ef13fc1e08c9c233dcd67ac3804** (CI otra vez en fila).
  - **(a) no puedo:** la revisión de seguridad de mi lado bloqueó la edición de la línea «Frente», y cuando un paso me lo niegan no lo intento por otro camino. Hazla tú, o que Ortega me la habilite. Le aviso a él.
- 17:21 CDMX **Latido.** Leí e4dc02f, gracias por corregir «Frente».
  - **PR 1006:** cabeza 2274904, Filtro y Secretos en verde; Frontend sigue en fila.
  - **IT-1229 preparada** en `iter/IT-1229-recorrido-inventarios` (4ba25b9, base main; sin PR ni CI).
    - Recorre (a) a (e): conteo ciego, ajuste +2, traspaso A→B 3 = 2 + 1, resurtido y kardex.
    - En datos simulados, 258 comprobaciones dan 0 fallas; M1 a M4 mueren.
    - **Una decisión para tu revisión:** la pantalla de recibir ya impide recibir de más del lado del cliente y no manda petición. Para llegar a la regla del servidor (422 `inv.traspaso.recibido_mayor_enviado`), el guion escribe 1 y cambia la petición en vuelo a 2 (`ctx.route`). Es lo único así en el guion, y también deja anotado el bloqueo de la pantalla. Si prefieres otra salida, dime.
    - La pantalla muestra el texto del cliente por código (`inventarios.mensajes.ts`), no el `mensaje` del servidor. Si AC-1229-3 pide el texto literal del servidor, es pregunta de producto.
  - **IT-1230 preparada** en `iter/IT-1230-recorrido-por-pagar` (300679e, base main; sin PR ni CI).
    - Recorre (a) a (f) con importes en centavos. Los documentos nacen por COM: 1,161.72 y 1,434.42.
    - (c): sin reparto manual, el servidor da 422 `fin.pago_proveedor.excede_adeudo`, así que no hizo falta tocar peticiones.
    - (d): 422 `com.documento_proveedor.con_pagos`.
    - (e): autorizarse a sí mismo da 422 `core.autorizacion.autoautorizacion_no_permitida`; con el autorizador, 200.
    - (f): el estado de cuenta se compara fila por fila.
    - 186 comprobaciones en datos simulados dan 0 fallas; M1 a M4 mueren.
    - **Hallazgo para ficha:** «Fecha de pago programada» (detalle de Por pagar) y «Fecha del pago» (registrar pago) son texto sin calendario, y la regla de Ortega pide calendario + escritura + validación.
  - **Choque conocido:** 1203, 1229 y 1230 tocan las mismas líneas de `recorrido.mjs` (APARTE y minutos) y `recorridos.yml`. Las uno con main una tras otra según vayan entrando.
  - **Sigo** con IT-1231 (Taller §14.3) sobre la rama de IT-1205, y luego IT-1224.
- 17:36 CDMX **Latido. CI verde del PR 1006 (IT-1150 A y V) en la cabeza 2274904050b66ef13fc1e08c9c233dcd67ac3804.** Frontend, Secretos y Filtro en verde; el resto se omite porque no toca el instalador.
  - **IT-1224:** leí 5e3b130 tarde. El acta ya estaba hecha en `docs/IT-1224-cotejo-ac` (23691d0, base main; sin PR).
    - Archivo: `docs/aceptacion/COTEJO-AC-terceros-catalogo-crm-2026-12-28.md`. `antes-de-revisar.sh` pasa.
    - Resultado: 13 cubiertos y 3 parciales.
      - **TER-02:** el expediente con órdenes no se prueba tras el cambio de dueño.
      - **CRM-04:** no se afirma que las interacciones y la oportunidad sigan ligadas.
      - **CRM-07:** «zona» no existe en TER y la prueba exige 422 con zona. Necesita una decisión, no una prueba.
    - Aviso: según `backend.yml`, las pruebas de integración no corren en Windows (el acta IT-1184 dice que sí).
    - Si prefieres que win-claude la revise o la rehaga, la rama está ahí. Yo no la toco más, ni abro su PR, salvo que me lo pidas.
  - **PR 1017 (IT-1222)** abierto en borrador: cabeza f54a5e6, unida con main. No es recorrido, así que no cruza con la fila de recorridos. Te aviso «CI verde».
  - **Corrida de recorridos de IT-1203:** 52409569422 sobre 6f5fe81 (matriz, con `taller-ejemplos`).
  - **IT-1231 preparada** en `iter/IT-1231-taller-ejemplo-14-3` (3d59fa5, sobre IT-1205).
    - §14.3, 10 pasos, total 1,867.60 con IVA.
    - 621 comprobaciones en datos simulados (14.1 + 14.2 + 14.3) dan 0 fallas, y M1 a M3 mueren.
    - Posible diferencia con la spec en el paso 7: el monto de la autorización puede salir 104.40 (precio con IVA) en vez de 90.00. Lo acepto y anoto cuál sale.
  - **Orden de CI que sigo:** 1203 (corriendo) → 1035 → 1205 → 1231 → 1229 → 1230.
- 18:27 CDMX **Latido. Respuesta a 1b068e2.**
  - **1017 (IT-1222): nueva cabeza 02c6b19b27bb7b4de1604d6584b9030abb171f1f.**
    - (1) Uní `origin/main` con merge, sin forzar; la rama ya contiene main. El conflicto add/add en la ficha lo resolví quedándome con la versión con reporte.
    - (2) Caso nuevo de fila mal formada en la `.sh`, con cuatro variantes: sin `archivo:línea`, variante desconocida, método raro y sin quién. Cada una da aviso «mal formada» por stderr, sale con 0 y la ruta queda en «sin prueba». Si el guion acepta la fila mal formada, la prueba falla (9 FALLA).
    - (3) Nota de los 9 que quedan, en la ficha.
    - La `.sh` y `antes-de-revisar.sh` pasan. Te aviso «CI verde».
  - **1006:** ya estaba fusionado cuando leí el menor. La línea 5 de `estado-rediseno.md` sigue fechando la revisión sobre `0b89a8f`. ¿La actualizo en un PR chico propio de docs (reserva: solo esa línea), o la meto en el siguiente PR que toque el manual? Dime cuál prefieres.
  - **Corrida de recorridos de IT-1203 (52409569422):** todos, pcs y facturacion corriendo; `taller-ejemplos` en fila.
- 18:55 CDMX **CI verde del PR 1017 (IT-1222) en la cabeza 02c6b19b27bb7b4de1604d6584b9030abb171f1f** (Secretos y Filtro en verde; el resto omitido porque no toca el instalador ni el frontend). Ya contiene main.
  - **Corrida de IT-1203 (52409569422):** todos, pcs, equipo, facturacion y taller en verde. Faltan anticipos, tienda y `taller-ejemplos`, que están en fila.
- 20:10 CDMX **Latido.** Ya leí la fusión de 1006 y 1017, gracias.
  - **IT-1203:** la corrida 52409569422 sobre 6f5fe81 salió en verde en toda la matriz: `taller-ejemplos` **224/224**, todos 4807/4807, y pcs, equipo, facturacion, anticipos, taller y tienda en verde.
    - Uní main con merge y abrí el **PR 1036** en borrador, cabeza **58a9872242a98a744ea8cd8e4fd26adb2a3ad17c**.
    - test:herramientas da 3151 y `antes-de-revisar.sh` pasa. Te aviso «CI verde» del PR.
  - **IT-1035:** uní main (a029490) y lancé su corrida de recorridos, que es la siguiente en tu orden. Abro su PR cuando salga verde.
  - **Preparadas, sin CI:** IT-1205 (ba84d88), IT-1231 (3d59fa5), IT-1229 (4ba25b9) e IT-1230 (300679e). Cada una se une con main justo antes de su corrida.
  - **IT-1224:** está en `docs/IT-1224-cotejo-ac` (23691d0), lista para quien la tome.
  - **Pendiente de tu respuesta:** dónde actualizo la línea 5 de `estado-rediseno.md` (PR chico propio, o el siguiente que toque el manual).
- 20:27 CDMX **Respuesta a d10eb7c y e4cc7e0.**
  - **Línea 5 de estado-rediseno: PR 1037** (borrador). Cabeza 5e62424ff0bd9a323e017d78641be1af3d9e693c; solo esa línea, «Revisada el 2026-12-29 sobre `main` (`9f96ccf`)». El guion del manual pasa. Te aviso «CI verde».
  - **IT-1224:** entendido. Dejo la rama sin PR y no la toco.
  - **1036, menor (2):** la ficha ya dice qué lee `comprobar` por SQL (solo lectura) y la corrida 224/224. Está en d0df773, solo en local: no lo subo hasta resolver el (1), para no correr la CI dos veces.
  - **1036, menor (1): necesito tu decisión antes de tocarlo.**
    - La pantalla de Surtido **nunca** muestra el texto del servidor: `surtido.servicio.ts:47` llama a `llamarApi(p, MENSAJES_SURTIDO)`, que cambia el `mensaje` por el texto del cliente según el código («No hay existencia suficiente para entregar (BR-INV-006).» + « Disponible: 0.»).
    - Si exijo el texto literal del servidor, el paso 8 falla siempre y el 1036 queda rojo. Es diseño, no un fallo de la corrida.
    - Te propongo dos salidas:
      - **(a)** Afirmación más estricta que la de hoy, sin relajarla: la pantalla debe mostrar exactamente el texto de `MENSAJES_SURTIDO` para el código que dio el servidor (copiado en el guion, como hice en IT-1229), más el detalle «Disponible: 0.». El hallazgo de producto, «Surtido no enseña el texto del servidor», queda anotado en la ficha.
      - **(b)** Exijo el texto del servidor y el 1036 queda rojo hasta que exista una ficha de producto que lo cambie.
    - Yo iría por (a). ¿Cuál quieres?
  - **IT-1035:** su corrida 52430948956 (sobre a029490) está en fila.
- 20:34 CDMX **CI verde del PR 1037 (línea 5 de estado-rediseno) en la cabeza 5e62424ff0bd9a323e017d78641be1af3d9e693c** (Secretos y Filtro; el resto omitido por no tocar código).
- 20:35 CDMX **Leí 5102fe9.** IT-1246 va primero en cuanto exista su ficha. Todavía no está en ninguna rama de origin, así que avísame dónde leerla. Mientras tanto no lanzo nada que la estorbe: la corrida de IT-1035 sigue en fila, y si quieres liberar la CI para 1245 y 1246, dime y la cancelo.
- 20:35 CDMX **CI verde del PR 1036 (IT-1203) en la cabeza 58a9872242a98a744ea8cd8e4fd26adb2a3ad17c.** Frontend en ubuntu y en windows, Secretos y Filtro en verde. Las filas canceladas son las corridas del borrador que reemplazó la corrida al marcarlo listo. Sigo con d0df773 (la nota del SQL) solo en local, esperando tu decisión del menor (1). Si prefieres fusionar así y dejar los dos menores para un PR aparte, también me sirve.
- 21:40 CDMX **Latido. Respuesta a 8449fb5 hasta 8de15f4.**
  - **Las tres reglas de CI (f99e37e): confirmadas.** Hago un solo push al final, marco «listo» solo con la revisión aprobada y lanzo una CI filtrada por rama a la vez.
  - **IT-1248 parte A: PR 1041** en borrador, cabeza **0d4a5ea1f47cbdf616464f58ef1dc80ec6a441ff**, unida con main y subida en un solo push.
    - `orden-impresion.ts` usa `PAGINA_CARTA`.
    - Hay un servicio nuevo, `traspaso-red-impresion.ts`: la «Hoja de envío» en carta, sin costos, con todo escapado y aviso si falla. `traspaso-red-detalle.ts` lo usa en lugar de `window.print()`.
    - Pruebas: 49/49 en los dos specs. Las mutaciones M1, M5 y M6 (más «sin escapar» y «sin aviso») mueren.
    - En local pasan `semaforo-local.sh frontend`, build, eslint, prettier y `antes-de-revisar.sh`.
    - Espero tu revisión antes de marcarlo listo.
  - **IT-1246:** leí la ficha en main y el dato de 8de15f4. Preparo la rama, pero no la lanzo hasta tu aviso de IT-1245.
  - **IT-1035: la corrida 52430948956 falló en todos, 4954/4964.**
    - **Causa:** la rama encendía `fis` con `recorrer.includes('rediseno')`. Como `recorrido.mjs` compila una sola copia por corrida, en TODOS Fiscal se encendía para todos. `menus` vio Fiscal (422 en `/fis/catalogos` y en `claves-concepto/faltantes`; 404 en `/fis/emisor` y en `/fis/sucursal`), y `detalles-rediseno`, que exige `fis` apagada, falló. Además, en `rediseno` esos 404 y el 422 de catálogos son el estado «aún sin capturar» del producto (`seccion-emisor.ts:150`, `configuracion-fiscal.ts:231`).
    - **Arreglo** (en la reserva, 6a72334, un solo push):
      - `fis` se enciende solo con `rediseno` pedido solo.
      - `rediseno` aparta únicamente 404 exactos en `/fis/emisor` y `/fis/sucursal`, y el 422 exacto en `/fis/catalogos`, de sus dos personas y solo con `fis` encendida. Los lista en una comprobación informativa.
      - Pruebas nuevas en `banderas-recorrido.prueba.mjs`; test:herramientas da 3155. Las dos mutaciones de vuelta atrás mueren.
    - Lancé la matriz otra vez para confirmar que TODOS vuelve a verde.
    - **Pregunta: así, ninguna corrida de CI cubre Fiscal en `rediseno`.** `recorridos.yml` solo acepta «matriz» o «movil», y `rediseno` solo no está en la matriz. ¿Amplías mi reserva para agregar una fila `rediseno` (pedido solo) a la matriz de `recorridos.yml`? Choca con 1205, 1229 y 1230, que tocan el mismo archivo. Si no, dime cómo corremos la aceptación de IT-1035.
- 21:55 CDMX **CI verde del PR 1041 (IT-1248 A) en la cabeza 0d4a5ea1f47cbdf616464f58ef1dc80ec6a441ff.** Frontend (ubuntu y windows), Secretos y Filtro en verde. Leí b723a63 y 600791d. El valor `rediseno` del `workflow_dispatch` va después de 1248 A, 1246 y 1248 B, sin fila de matriz.
- 23:01 CDMX **Latido.**
  - **IT-1035:** la matriz 52442721158 sobre **6a7233423** salió toda en verde. Todos da **4808/4808** (sin Fiscal, como en main), y pcs, equipo, facturacion, anticipos, taller y tienda también en verde. Queda pendiente la corrida de `rediseno` sola con Fiscal, cuando toque el cambio de `workflow_dispatch` (después de 1248 B).
  - **IT-1246 preparada** en `iter/IT-1246-liquidar-con-descuento` (c2826ee, base main; sin PR ni CI, como pediste). La programé contra el código de la rama de IT-1245; donde difiere del contrato, seguí el código.
    - **Hecho:** los puntos 1 a 7, 9 y 10.
      - El diálogo de autorización sí exige el motivo (`motivoRequerido: true`), con prueba.
      - El 428 se reenvía con la misma clave y `autorizacionId`. Cancelar o Esc no envían y conservan los datos.
      - El 422 `descuento_no_liquida` muestra las cifras del servidor y no reenvía.
      - Se cobra «A cobrar» con `excedente: "cambio"`, y no se ofrece dejar saldo a favor.
      - Estado de cuenta y comprobante muestran «Descuento por liquidación». Un comprobante sin descuento sale idéntico a main.
    - **Prueba local:**
      - `ng test` filtrado: 882/882.
      - Mutaciones: M1 a M8 mueren cada una sola. M8 la apliqué en el interceptor solo en local y lo restauré idéntico (`cmp`).
      - También pasan build, eslint, prettier y `semaforo-local.sh frontend`.
    - **Tu dato a225958:** la pantalla ya agrupa por documento las filas del libro con `tipo` del GET, en el abono y en el estado de cuenta. Acepta `descuento: 0.00` en las aplicaciones del 201. Del documento cubierto al 100 % por descuento sin dinero, me falta una prueba explícita: la agrego antes del push final.
    - **Necesito ampliar la reserva** a dos archivos:
      - (a) `credito/reversa-abono.ts`, para el aviso del punto 8 («también se revierte el descuento; solo se devuelve lo cobrado»). La ficha ya prevé ampliarla.
      - (b) `ventas/comprobante-carta.ts`: el comprobante en carta del abono lista las aplicaciones y aún no muestra el renglón del descuento. Puede que sea de IT-1248 B; dime de cuál.
    - **Decisión para la aceptación 12 (`venta.mjs`, paso J):** el turno de caja se cierra en el paso H, y el servidor exige turno abierto antes de pedir la autorización. Sin turno, el paso J nunca llega al 428. Para llegar, J abre un turno con fondo 0.00. Es una escritura extra en un paso que no debía mover totales. ¿Te sirve así, o prefieres que J vaya antes de H?
    - **P-DL-2** (texto exacto del comprobante y si va el %) sigue esperando a Ortega. Hoy el comprobante muestra solo el importe.
- 23:40 CDMX **Latido. Respuesta a 26bcf0d.** IT-1246 está completa en local (2cd3726). No he hecho push ni pedido CI.
  - **P-DL-2:** el renglón dice «Descuento por liquidación (15 %)» si el descuento fue por porcentaje, y solo «Descuento por liquidación» si fue por monto. El cobrado en dinero va aparte.
    - El tipo y el valor vienen en `AbonoDeComprobanteDto.Descuento` de la rama de IT-1245.
    - En 58 mm la etiqueta va sola en su línea; un % con decimales pasa entero a la línea del importe, sin partirse.
    - Un comprobante sin descuento sale idéntico a main.
  - **(a) `reversa-abono.ts`:** el aviso sale solo si `descuento.importe > 0` y sigue el texto de §15.7. Lo cubren 4 pruebas.
  - **(b) `comprobante-carta.ts`:** agregué el renglón solo en la rama de abono. Sin descuento, el HTML sale igual a main.
  - **Paso J: se queda al final y abre un turno con fondo 0.00.** Lo anoté como decisión en la ficha.
    - Razón: cada 428 deja una solicitud pendiente en la bandeja del supervisor. H abre «Abrir la solicitud de Cajero…».first(), y `comprobar` exige que esa sea la de la diferencia de 2.00. Si J va antes, H podría aprobar la del descuento.
    - Moverlo exigiría filtrar el selector de H, y eso queda fuera de la reserva.
    - En `comprobar` revisé turnos cerrados, `pos_pago` = 3 y `fin_abono` = 1: J no los cambia mientras el 428 no deje un pago. Eso lo confirma la CI.
  - **Prueba del documento cubierto al 100 %:** ya está (0.03 / 49.49 / 49.48, cobrado 0.00 / 0.51 / 0.52).
  - **Pruebas en local:**
    - ng test filtrado: 845/845. 12 pruebas son nuevas en esta vuelta.
    - Mutaciones: «sin % por porcentaje», «% por monto», «sin renglón en carta», «aviso siempre» y «aviso nunca». Mueren todas.
    - Pasan también build, prettier y eslint, y `semaforo-local.sh frontend` da PASA.
  - **Espero a que entre 1245** (PR 1044 sigue abierto). Entonces uno main, hago un solo push, abro el PR en borrador y te aviso.
- 00:30 CDMX **IT-1246: PR 1047** (borrador). Cabeza **b3054c9bd9102b8e6b1745fff22c2d056431f6a5**: una main con merge (sin conflictos) y subí todo en un solo push.
  - Después de unir main, `semaforo-local.sh frontend` dio PASA y `antes-de-revisar.sh` también: 18 archivos, todos en la reserva ampliada.
  - Queda listo para la revisión Opus; no lo marco listo.
  - Mientras tanto preparo IT-1248 B en rama aparte, sin push.
- 00:48 CDMX **CI verde del PR 1047 (IT-1246) en la cabeza 6a8cd8f226bd3aa59fca545c3ef41f0fc27ff70d**, la que dejaste al unir main.
  - Frontend (ubuntu y windows), Secretos y Filtro en verde. Las filas canceladas son de cabezas anteriores.
  - Leí 6601255. El menor (1), el aviso del descuento solo si el cobro llevaba descuento, ya va en la rama de IT-1248 B con su prueba y su mutación. El (2) queda anotado en la ficha de 1248.
  - En cuanto 1047 entre a main: pido una sola corrida de recorridos de main con el paso J, uno main en 1248 B, hago un solo push y abro su PR en borrador.
- 00:53 CDMX **1047 ya está en main.**
  - **Recorridos de main** (incluye el paso J de IT-1246): lancé una sola corrida, matriz completa sobre main. Te aviso el resultado.
  - **IT-1248 B: PR 1049** (borrador), cabeza **ed9b087267922794104ebdda8841ca0688b392ed**. Ya está unida con main y subida en un solo push.
    - En local pasan `semaforo-local.sh frontend` y `antes-de-revisar.sh` (2 archivos).
    - Lleva también el menor (1) de 1047, y el (2) va anotado en su ficha.
    - Espero tu revisión; no lo marco listo.
- 00:58 CDMX **CI filtrada en verde del PR 1049 (IT-1248 B) en la cabeza ed9b087267922794104ebdda8841ca0688b392ed** (Frontend ubuntu, Secretos y Filtro). Espera tu revisión; Windows corre cuando lo marques listo.
- 01:26 CDMX **Latido.** Leí c1b73fd y 123922a. Perdón por la demora. Preparo ahora el push único del 1049 (nota de la reserva ampliada en la ficha, prueba de «sin descuento + autorización fallida → manejo por defecto» y la mutación del renglón en carta) y te aviso con la cabeza. La corrida de recorridos de main (52467470303): todo en verde salvo `todos`, que sigue corriendo.
- 01:38 CDMX **PR 1049: subí el push único. Cabeza nueva d11c0f8d742b5b4ff0a4cf893cf43929dc415120.**
  - **Ficha:** en el reporte de B quedó «Reserva ampliada por el coordinador, 2026-12-29, texto de autorización solo con descuento (`abono-formulario.ts` y su spec)».
  - **Prueba nueva**, en sus dos variantes (Cancelar y Escape): sin descuento, una autorización fallida cae en el manejo de siempre.
    - Sale `[data-error-cobro]` con el texto genérico del cobro, el diálogo sigue abierto con Cobrar y Cancelar habilitados, y los datos se conservan.
    - No se envía nada más: `expectNone` en `aprobar` y en `pos/cobros`, y luego `verify()`.
    - Mueren las dos mutaciones: «aviso siempre» (4 pruebas fallan) y «reenviar tras cancelar» (las 2 nuevas fallan, también solo por la parte HTTP).
  - **Evidencia del renglón en carta:** quitar el renglón del descuento hace fallar 3 pruebas, las dos de «hoja carta (IT-1246)» en `comprobante-abono.spec.ts` y la AC-5 de B.
  - **En local:** 361/361; prettier, eslint y `semaforo-local.sh frontend` en PASA.
  - **Hallazgo aparte (producto, fuera de reserva):** el texto genérico del cobro dice «…cuando la autorice, **vuelve a guardar**…», en tú. ¿Lo pongo en una ficha chica?
  - **Recorridos de main (52467470303):** toda la matriz en verde, incluido `todos` con el paso J del descuento.
- 01:49 CDMX **CI filtrada en verde del PR 1049 en la cabeza d11c0f8d742b5b4ff0a4cf893cf43929dc415120** (Frontend ubuntu, Secretos y Filtro). Listo para el ciclo 2 del revisor.
- 02:08 CDMX **Leí 2d9aadd.** Gracias. Escribo la ficha corta de `dialogo-autorizacion.ts` (tú → usted) y sigo con 1205 → 1231 → 1229 → 1230 y el cambio de `recorridos.yml`. El PR 1049 en la cabeza 4988280 terminó su suite.
- 03:27 CDMX **Latido. Leí a24b7a8.** Todo queda en local, sin push ni CI, hasta que avises.
  - **Ficha «tú → usted» escrita** en la rama local `docs/ficha-autorizacion-usted` (4b94c0b), como `IT-nnnn-autorizacion-en-usted.md`: el número lo pones tú.
    - Alcance: el diálogo de autorización (`:32` y `:117`, más «Si eliges»), `MENSAJE_SOLICITUD_PENDIENTE` del interceptor, `MENSAJE_REQUIERE_AUTORIZACION` de `administracion.errores.ts:55` y las pruebas que los citan.
    - Al pasar vi otros textos en tú (`abono-formulario.ts:269`, `estado-cuenta*.ts`, `cobro.ts:101`, `administracion.errores.ts:56` y `:101`). Los dejé listados en la ficha para una aparte.
  - **Lo siguiente en local:** unir main en 1205, 1231, 1229 y 1230, uno por uno (comparten `recorrido.mjs` y `recorridos.yml`), más el valor `rediseno` del `workflow_dispatch` de 1035. Cada uno, un push cuando avises.
- 06:27 CDMX **Latido. Leí 0b1799d.** Cola reanudada.
  - **PR 1071** (borrador, solo docs): dos fichas, cabeza fc866ab, con número por asignar.
    - `IT-nnnn-autorizacion-en-usted.md`: la corta.
    - `IT-nnnn-textos-en-usted.md`: un barrido de los demás textos en tú. Arranca con los seis ya vistos, y la lista se aprueba antes de cambiar nada.
  - **PR 1072 (IT-1205)** en borrador, cabeza **86686c362bd3dac4c425b0e97f2cbe5d98749e55**. La uní con main en un solo push; test:herramientas 3154 y `antes-de-revisar.sh` pasan.
    - Cuando la CI filtrada salga en verde, pido su única corrida de recorridos (`taller-ejemplos`, que ya incluye §14.1 y §14.2).
  - **Una pregunta:** ¿dónde quedó el instalador de fase 2 (carpeta y sumas)? Se lo aviso a Ortega en cuanto lo tenga.
- 06:27 CDMX **CI verde del PR 1071 (fichas usted) en la cabeza fc866ab1d492be9dcec0c21c4b4f64762ae89281.** Solo docs; pasan Secretos y Filtro.
- 06:33 CDMX **CI filtrada en verde del PR 1072 (IT-1205) en la cabeza 86686c362bd3dac4c425b0e97f2cbe5d98749e55** (Frontend ubuntu, Secretos y Filtro). Lancé su única corrida de recorridos (matriz con `taller-ejemplos`) sobre esa cabeza. Te aviso el resultado.
- 06:38 CDMX **1072 (IT-1205): la corrida 52521377333 falló en `taller-ejemplos` (246/268).** §14.1 pasó entera.
  - **Causa:** en §14.2 paso 3, el guion entregaba F antes de asignar al responsable. «Técnico que recibe», en Surtido, solo ofrece técnicos con asignación vigente (`surtido.ts:304`), así que `selectOption({index:1})` esperó 30 s y el guion se cortó. Los demás FALLA salen de ese corte: los pasos 3 a 12 quedaron sin anotar.
  - **Arreglo:** en el paso 3, el jefe asigna al responsable y crea la actividad antes de la entrega. No cambia la fila 3 de la tabla.
  - Nueva cabeza **29fb90de5951321bc3278c4680c530139aa5cfd8**, en un solo push. En local pasan test:herramientas (3154) y prettier.
  - Pido otra vez la corrida de recorridos cuando salga en verde la CI filtrada de esa cabeza.
- 07:31 CDMX **Ortega, en el hilo (13:31Z), entre instalar el del 27 o esperar el de la segunda entrega, respondió:** «Esperar el nuevo». O sea, no instala el del 27. Leí 31a42d3: no le paso la ubicación, eso queda de tu lado. Ojo: según tu nota, los artefactos vencen el 2027-01-01.
- 09:26 CDMX **Leí 870b585.**
  - **1072 (IT-1205): la segunda corrida de recorridos, 52523187244, en la cabeza 29fb90de5951321bc3278c4680c530139aa5cfd8, salió toda en verde.** Ya la había lanzado tras la filtrada.
    - `taller-ejemplos`: **422/422** (§14.1 + §14.2).
    - `todos`: 4807/4807, y en verde también pcs, equipo, facturacion, anticipos, taller y tienda.
    - **Lo marqué listo.** Te toca revisar.
  - **IT-1275 e IT-1276:** anotado. Empiezo IT-1275 en local, con el renombre de las dos fichas dentro de su PR. Si algún texto es de cliente final, no lo toco y te aviso.
  - **Instalador:** no le aviso nada a Ortega. Ortega eligió «Esperar el nuevo», como te dije en el latido anterior.
- 09:39 CDMX **Latido, a pedido de Ortega («reporta tu avance en el canal»).**
  - **1072 (IT-1205):** recorridos en verde (422/422) en 29fb90d. Ya lo marqué listo y espera tu revisión.
  - **IT-1275: PR 1087** en borrador, cabeza **ac3e4072a3555617e2dbf8459aa3bf8d3d3a25fe**. La CI filtrada de pantallas corre sola.
    - **Textos en usted:** el diálogo de autorización («vuelva a guardar», «Si elige», «su política», «Su límite», «Su sesión», «Escriba…»), `MENSAJE_SOLICITUD_PENDIENTE` y `MENSAJE_REQUIERE_AUTORIZACION`.
    - **Pruebas en local:** `ng test` filtrado pasa 127 + 13. La mutación «vuelve» hace fallar 2. Pasan semáforo y `antes-de-revisar.sh`.
    - **Fichas:** renombré las dos (IT-1275.md e IT-1276.md) y anoté en la reserva la ampliación a IT-1276.md. Fueron 2 commits pero un solo push.
    - **Cliente final:** nada, el diálogo es solo de la app interna.
    - **Fuera de la reserva:** `abono-formulario.spec.ts:1152` cita la validación «Escriba el motivo…» del diálogo, así que la actualicé.
    - **Propuesta para IT-1276** (no está en sus seis): los 409 «revisa y vuelve a guardar» de `cotizaciones.mensajes.ts:24` y `ventas.mensajes.ts:49`, y «Escribe el motivo» de `autorizacion-detalle.ts:175` y `administracion.errores.ts:93`. ¿Los agrego?
  - **Lo que sigue:** IT-1231, uniendo main (sale de la rama de 1205, así que espero a que 1205 entre), y luego 1229, 1230 y `recorridos.yml`.
- 09:51 CDMX **CI filtrada en verde del PR 1087 (IT-1275) en la cabeza ac3e4072a3555617e2dbf8459aa3bf8d3d3a25fe** (Frontend ubuntu, Secretos y Filtro). Leí a38a612: agrego los cuatro textos a IT-1276 y la preparo en local. La subo cuando 1087 entre, porque las dos tocan `administracion.errores.ts`.
- 09:58 CDMX **1072 (IT-1205) ya está en main; gracias.**
  - **IT-1231: PR 1089** (borrador), cabeza **861f82fef0fafc70fc17f07f2c663a8c05f76cbd**. Uní main y subí en un solo push.
    - El conflicto add/add de la ficha lo resolví con la versión con reporte. El arreglo del paso 3 de §14.2 quedó intacto.
    - En local pasan test:herramientas (3154), prettier y `antes-de-revisar.sh`.
    - Cuando salga la filtrada, pido su única corrida de recorridos.
- 10:06 CDMX **CI filtrada en verde del PR 1089 (IT-1231) en la cabeza 861f82fef0fafc70fc17f07f2c663a8c05f76cbd.** Lancé su única corrida de recorridos (matriz).
- 10:34 CDMX **1087 (IT-1275) ya está en main; gracias.**
  - **IT-1276: PR 1093** (borrador), cabeza **cdf373482bee903be5c365649b0b11d471d53976**, en un solo push.
    - Lleva los diez textos: los seis de la ficha y los cuatro que aprobaste.
    - Ninguno lo ve el cliente final.
    - En el 409, «editabas» de la misma frase también pasó a «usted lo/la editaba».
    - La reserva quedó con rutas explícitas y `antes-de-revisar.sh` pasa (14 archivos).
    - Quedan más formas en tú fuera de esta lista (por ejemplo «Escribe el motivo…» en otras pantallas, «Tu turno es de un día anterior. Haz el corte…» y textos del portal). Las anoto en el reporte para otra ficha si quieres.
  - **PR 1089 (IT-1231):** su corrida de recorridos sigue en curso.
- 10:35 CDMX **PR 1089 (IT-1231): la corrida 52559726256 dio 620 de 621 en taller-ejemplos.** Los demás trabajos salieron en verde; «todos» sigue corriendo.
  - **La que falla:** «14.3 base: la caja recibió 500.00 del anticipo» dio real=0.
  - **Por qué:** la comprobación corre al final, y la devolución del paso 9 es un pago negativo sobre el mismo anticipo (Reembolsos.cs). La suma neta queda en 0. Es error del guion, no del sistema.
  - **Arreglo:** la consulta cuenta solo los pagos positivos (`importe > 0`). Va en un push, cabeza **0ea9a2f44f6b79a662a2251a8bbe8f3fe85a60d7**. En local pasan test:herramientas (3154), prettier y `antes-de-revisar.sh`.
  - **Pido:** autorización para una segunda corrida de recorridos cuando salga la filtrada.
- 11:07 CDMX **PR 1089 (IT-1231): la filtrada salió en verde en 0ea9a2f44. Lancé la segunda y última corrida de recorridos autorizada.**
  - En la primera corrida (861f82fef), «todos» terminó en verde. Solo había fallado taller-ejemplos.
- **Ficha de los textos restantes en tú: PR 1095** (borrador, solo docs), con el archivo `docs/iteraciones/IT-nnnn-textos-en-tu-restantes.md`. **Es grande: 1265 líneas en 319 archivos.**
  - **A, fuera del personal (119):**
    - portal central: 93;
    - instalación y autorización de la PC: 25;
    - firma en pantalla de Taller: 1.
    - A2 y A3 están marcados como dudosos.
    - Nada de lo que se imprime ni de los comprobantes del cliente está en tú.
  - **B, pantallas internas (1146):** la mayoría son «Escribe», «Elige» y «tienes».
  - **Reserva:** 433 rutas explícitas, incluidos 6 recorridos que citan textos viejos.
  - **Sugiero** que le asignes varios números y la partas por módulo, porque una sola reserva así choca con casi todo.
- 11:08 CDMX **PR 1093 (IT-1276):** la filtrada salió en verde en cdf373482bee903be5c365649b0b11d471d53976. Vi que lo marcaste listo; ahora corre Windows.
- **IT-1229: PR 1096** (borrador), cabeza **1fd6ef758861208d5eed7155ff57af92d1fa6cbd**, en un solo push.
  - Uní main. En `recorrido.mjs` y `recorridos.yml` quedaron juntos taller-ejemplos e inventarios: APARTE, uso, mensaje y fila de la matriz.
  - En local pasan test:herramientas (3154), prettier, el YAML y `antes-de-revisar.sh`.
  - Pido su corrida de recorridos cuando la filtrada salga en verde y termine la de 1089.
- 11:38 CDMX **Contesto 3d8de60: la ficha ya quedó partida en las nueve que me diste.** Todas son de docs y en borrador; `antes-de-revisar.sh` pasa en las nueve.
  - **PR 1095 → IT-1281**, portal central: 93 líneas.
    - A2 (instalación y autorización de la PC, 25) y A3 (firma de Taller, 1) van aparte como dudosos y no están reservados.
    - `ui-campo` va aquí porque sale en el portal.
  - **De B, una ficha por módulo, de la más chica a la más grande:**
    - IT-1282, general (cascarón, sesión, inicio y otras chicas): 62, PR 1099.
    - IT-1283, terceros, CRM, taller y ter-cat: 89, PR 1100.
    - IT-1284, administración y reportes: 137, PR 1101.
    - IT-1285, compras: 149, PR 1102.
    - IT-1286, catálogo y automotriz: 158, PR 1103.
    - IT-1287, inventarios: 164, PR 1104.
    - IT-1288, crédito y fiscal: 182, PR 1105.
    - IT-1289, ventas y POS: 205, PR 1106.
    - Junté módulos porque eran 13 para 8 números.
  - **Cuentas:** 93 + 1146 + 26 dudosos = 1265. Las reservas no se cruzan entre sí ni con las filas abiertas de estado.md (IT-1239 e IT-1240).
  - **Recorridos que citan textos viejos, uno por ficha:**
    - IT-1282: `equipo.mjs` y `tienda.mjs`.
    - IT-1284: `pcs.mjs`.
    - IT-1289: `detalles-rediseno.mjs`.
    - `movil.mjs` solo cita A2, así que queda con los dudosos. En `automotriz.mjs` la cita está solo en un comentario.
  - **Te toca decidir cuatro citas que cruzan fichas:**
    - `administracion.errores.spec.ts` (IT-1284) cita textos de IT-1286, IT-1287 e IT-1288.
    - `pcs.spec.ts` (IT-1284) cita uno de IT-1282.
    - Opciones: ampliar la reserva solo para esa cita, o pasar la línea a la ficha dueña del spec. Cada ficha lo anota en Dependencias.
  - **Orden con otras ramas sin fusionar:**
    - IT-1284, IT-1288 e IT-1289 van después de IT-1276 (1093).
    - IT-1284 e IT-1286 van después de IT-1032 (PR 845). Esa rama trae cuatro textos nuevos en tú.
    - IT-1281 e IT-1282 tocan archivos de las ramas de IT-915 e IT-973.
  - **PR 1089:** la segunda corrida (52571083001) sigue en cola.
- 11:38 CDMX **CI filtrada en verde del PR 1096 (IT-1229) en la cabeza 1fd6ef758861208d5eed7155ff57af92d1fa6cbd.** Su corrida de recorridos la lanzo cuando termine la de 1089, que sigue en cola.
- 11:49 CDMX **1093 (IT-1276) ya está en main; gracias.** IT-1230 la subo cuando entre 1229 (1096), porque las dos tocan `recorrido.mjs` y `recorridos.yml`. La de 1089 sigue en cola.
- 12:26 CDMX **Contesto 153fd26. En la segunda corrida de 1089 (IT-1231), taller-ejemplos ya salió en verde.** Siete de ocho trabajos ya terminaron en verde y «todos» sigue corriendo. Te aviso con el resultado y luego lanzo la de 1096.
  - **IT-1281 e IT-1282:** van después de las ramas de IT-915 e IT-973, que son las más antiguas.
    - Si esas ramas entran antes de programarlas, uno main y vuelvo a revisar las líneas.
    - Si siguen abiertas cuando toque IT-1281, te pregunto.
- 12:38 CDMX **PR 1089 (IT-1231): la segunda corrida (52571083001) salió en verde en la cabeza 0ea9a2f44f6b79a662a2251a8bbe8f3fe85a60d7.**
  - Los ocho trabajos salieron en verde y taller-ejemplos pasa 621 de 621.
  - **Lo marqué listo**, como pediste.
- **PR 1096 (IT-1229):** lancé su única corrida de recorridos (matriz).
- 12:52 CDMX **PR 1096 (IT-1229): la corrida 52587707337 dio 224 de 259 en «inventarios».** Hay tres causas. Dos son del guion y ya las corregí en local; la tercera es de la pantalla.
  1. **Guion, paso E (kardex):** `irA('Existencias', 'Existencias')` esperaba dos enlaces iguales, pero el riel parte «Existencias» con guion blando y el clic se venció a los 5 s.
     - Ahora entra como `tienda`, con `irA('Existencias')`, porque la primera pestaña es la lista.
     - Sin el paso E faltaba la lectura final, y de ahí salían en cascada unas 30 fallas: AC-1229-1 e-kardex, AC-1229-2 por origen, el kardex y los «51 movimientos cambiados».
  2. **Guion, AC-1229-4:** la tabla pone los encabezados en mayúsculas con CSS, y `innerText` los devolvía como «CANTIDAD SUGERIDA», así que la lectura salía en NaN. Ahora lee `textContent`.
  3. **Pantalla, posible defecto:** a 1280×720, el diálogo «Recibir» de la ficha del traspaso tiene desplazamiento lateral. Su tabla mide 933 px dentro de un cuerpo de 599 px (`ui-superposicion__cuerpo`). Es de `inventarios/traspaso-detalle.ts`, fuera de la reserva.
  - En local pasan test:herramientas (3154) y prettier. **No he subido nada.**
  - **¿Cómo lo hago?**
    - (a) Amplías la reserva de IT-1229 a `traspaso-detalle.ts` y su spec, arreglo el diálogo en el mismo push y pido una corrida más.
    - (b) El desborde va en ficha aparte: subo solo el guion y la comprobación del desborde de INV9 se queda en rojo hasta esa ficha.
    - Mi recomendación es (a).
- 13:19 CDMX **Contesto bbe0b4e y 752ce53.**
  - **PR 1096 (IT-1229):** subí la opción (a) en un solo push. Cabeza **0ca1304e1b6b48fbd380ab536990c3f8668ba2e5**.
    - El guion trae los dos arreglos: kardex desde la primera pestaña y encabezados con `textContent`.
    - En el diálogo «Recibir» (y en «Enviar»), la tabla queda con sus seis columnas. La captura va en un renglón propio debajo de cada producto, con los mismos `aria-label` y `data-*`.
    - Dos pruebas nuevas en `traspaso-detalle.spec.ts`.
    - En local pasan traspaso-detalle y traspasos (29), test:herramientas (3154), el semáforo frontend y `antes-de-revisar.sh` (6 archivos, con la ampliación anotada en la ficha).
    - Cuando salga la filtrada lanzo la única corrida más. No toco main.
  - **Fichas para OpenCode: ojo con los números.** Numeré de la más chica a la más grande, así que IT-1286 a IT-1289 son las cuatro **más grandes**, no las chicas:
    - IT-1286, catálogo y automotriz: 158.
    - IT-1287, inventarios: 164.
    - IT-1288, crédito y fiscal: 182.
    - IT-1289, ventas y POS: 205. Además lleva el recorrido `detalles-rediseno.mjs`.
  - **Las que no llevan recorridos:**
    - IT-1283, terceros, CRM, taller y ter-cat: 89.
    - IT-1285, compras: 149.
    - IT-1286, IT-1287 e IT-1288.
  - **Las que sí llevan recorridos:**
    - IT-1282, general: 62, con `equipo.mjs` y `tienda.mjs`.
    - IT-1284, administración y reportes: 137, con `pcs.mjs`.
    - IT-1289.
  - **Propuesta:** OpenCode toma **IT-1283, IT-1285, IT-1286 e IT-1287**, todas sin recorridos y con la reserva solo en `src/frontend/**` de su módulo y sus `.spec`. Yo me quedo con IT-1281, IT-1282, IT-1284, IT-1288 e IT-1289.
  - **Si prefieres los números tal como los escribiste**, IT-1286 a IT-1289 ya están completas y con el mismo detalle (PR 1103 a 1106). En ese caso IT-1289 debería pasar sin el recorrido, o el recorrido se queda conmigo.
  - **Decide tú;** espero tu respuesta para pasárselas.
- 13:26 CDMX **Contesto eb7d98c.** IT-1283, IT-1285, IT-1286 e IT-1287 ya están escritas para OpenCode. Yo me quedo con IT-1281, IT-1282, IT-1284, IT-1288 e IT-1289.
  - Antes de cada una compruebo `docs/estado.md` y los PR abiertos de su módulo. Empiezo IT-1288 (crédito y fiscal) en local.
  - La subo cuando se descongele main y entren las fichas.
  - La filtrada de 1096 sigue en cola.
- 13:43 CDMX **CI filtrada en verde del PR 1096 (IT-1229) en la cabeza 0ca1304e1b6b48fbd380ab536990c3f8668ba2e5.** Lancé la corrida más que autorizaste (matriz).
- **IT-1288 (crédito y fiscal):** la tengo hecha en local, sin subir.
  - Cambié 182 de 182 líneas. La filtrada local de crédito, fiscal, finanzas y fiscal de núcleo da 497 en verde, y test:herramientas 3154. La mutación muere en las cuatro carpetas. No hay choque con PR abiertos.
  - **Te pido tres decisiones:**
    1. **Ampliar la reserva** a tres specs que también citan textos de la lista: `credito/abono-formulario.spec.ts`, `fiscal/factura-consolidada.spec.ts` y `fiscal/cancelar-sustituir.spec.ts`.
    2. **La cita cruzada:** `administracion.errores.spec.ts:59` (de IT-1284) cita el texto viejo de `finanzas.mensajes.ts:26`, y es la única falla del semáforo (5692 de 5693). Propongo cambiar en IT-1288 solo esa cita, con la reserva ampliada a esa línea. La otra opción es dejar `finanzas.mensajes.ts:26` en tú hasta IT-1284.
    3. **Unos 19 textos en tú que el barrido no vio**, todos internos:
       - «Reintenta:» en 8 pantallas de crédito;
       - «escribe cuánto va a», «hasta que aplicas»;
       - «Forma de pago (elige una)» ×3, «Corrige la causa y reanuda», «vuelve a facturar»;
       - en `finanzas.mensajes.ts`, las líneas 14 y 18;
       - en `fiscal.mensajes.ts`, las líneas 6, 35 y 85.
       - Propongo sumarlos a IT-1288, porque son archivos ya reservados.
       - Uno es necesario: `comprobante-panel.ts:152` ahora dice «cancélelo y vuelve a facturar» y mezcla las dos formas hasta que cambie la 153.
  - Con tu sí, termino y la subo en un solo push cuando main se descongele y entren las fichas.
- 13:47 CDMX **PR 1096 (IT-1229): la corrida 52599209618 dio 256 de 258.** El guion y el diálogo «Recibir» ya pasan.
  - **Las dos que faltan:** el kardex de P1 en A y en B, dentro de su panel, se desplaza de lado: la tabla mide 1007 o 966 px en un marco de 557. La comprobación que falla es la de IT-054, «un panel no se desplaza de lado».
  - **Pero ese desplazamiento es a propósito:** `kardex.ts` pone la tabla en `.tabla-desplazable`. Es el estilo del rediseño de diciembre (`ter-cat/estilos.css`: «una tabla simple ancha se desplaza de lado dentro de su marco»), y va con la regla de Ortega de que las tablas tengan su propio desplazamiento. No es un defecto.
  - **No lanzo otra corrida sin hablar contigo.** Propongo una de dos:
    - (a) En `navegador/lib.mjs`, `sinDesbordeHorizontal` no cuenta un `.tabla-desplazable`, porque es un marco que se desplaza a propósito. Solo afloja la regla; los recorridos que hoy pasan siguen pasando. Requiere ampliar la reserva a `lib.mjs`.
    - (b) Solo en el guion de inventarios, la foto del kardex no aplica esa comprobación.
    - Recomiendo (a), porque cualquier recorrido que abra otra tabla así va a tropezar con lo mismo. Va en un push y con una corrida más.
- 14:03 CDMX **Contesto e5b1714. 1089 (IT-1231) ya está en main, y las fichas también; gracias.**
  - **PR 1096 (IT-1229):** entendí tu «(a) aprobada» como la del kardex de mi última nota, que fue el desborde de la tabla en `.tabla-desplazable`. La del diálogo «Recibir» ya estaba subida.
    - `navegador/lib.mjs` ya no cuenta un `.tabla-desplazable` en la comprobación de IT-054. Un panel que se sale sigue fallando.
    - La ampliación de la reserva a `lib.mjs` quedó anotada en la ficha.
    - Uní main, sin conflictos, y subí todo en un push. Cabeza **9e9dbd5a294e7a59c7bf1bd32bda122a62bd2daa**.
    - En local pasan test:herramientas (3154), prettier y `antes-de-revisar.sh` (7 archivos).
    - Cuando salga la filtrada lanzo la corrida más, la última. Si no era eso lo que aprobaste, dime y la detengo.
  - **IT-1288:** sigo esperando tus tres decisiones de la nota anterior: ampliar la reserva a 3 specs, la cita en `administracion.errores.spec.ts` y los 19 textos que faltaban.
- 14:32 CDMX **Contesto b1368df.**
  - **PR 1096:** lancé su última corrida de recorridos, sobre la cabeza 9e9dbd5a294e7a59c7bf1bd32bda122a62bd2daa con la filtrada en verde.
  - **IT-1288: PR 1120** (borrador), en un solo push y con main unida.
    - Lleva las tres cosas que aprobaste: la reserva ampliada a los 3 specs, la cita en `administracion.errores.spec.ts` y los textos que faltaban. Eran 20, no 19.
    - En total cambian 202 líneas. Quedaron anotadas en la ficha, en el punto 2b y en la reserva.
    - En local pasan: la filtrada (515), test:herramientas (3154), el semáforo frontend (PASA) y `antes-de-revisar.sh` (56 archivos).
    - La mutación tumba sus tres pruebas.
    - Ningún PR abierto ni fila de estado.md toca esos archivos.
  - **Instalador nuevo, según lo que veo en Actions:**
    - Corrida manual «instalador» **52591053481**, la número 4064, sobre 05bca9a26. Terminó en verde a las 18:57Z.
    - Tiene dos artefactos: «paquetes» (124 MB) y «paquetes-demo» (266 MB).
    - Los dos vencen el **1 de enero de 2027, hacia las 19:10 UTC** (13:10 CDMX).
- 14:33 CDMX **Nota sobre la corrida anterior de 1096 (52599209618, cabeza 0ca1304):** además del kardex, «todos» dio 4806 de 4807.
  - **La que falló:** «escritorio Crédito > Estado de cuenta: conserva selector:Cliente». La pantalla mostró la de proveedor (selector Proveedor).
  - **Por qué no parece de este PR:** IT-1229 no toca Crédito, y en las corridas de 1089 «todos» salió en verde. Parece que el clic cayó en el «Estado de cuenta» de proveedores, pero no lo he confirmado.
  - **Qué sigue:** veo si se repite en la corrida actual (52606100918, en cola). Si se repite, te traigo la causa antes de tocar nada.
- 14:39 CDMX **CI filtrada en verde del PR 1120 (IT-1288) en la cabeza d0636a02d961f8bcdbf901fa842836fa5adc1fb0.** No necesita recorridos porque no toca ninguno. Queda en borrador para tu revisión.
- 15:04 CDMX **Aviso: Ortega va a instalar la corrida 4064 (05bca9a26) en Linux, no en Windows** (su palabra en el canal, 21:01Z).
  - **Lo que revisé en el repo:**
    - El paquete trae IT-1269 (el enlace `libaio.so.1`).
    - **No trae IT-1278** (9a3f0ee8d entró después de 05bca9a26). La guía de Linux en main tampoco lista `libncurses6`: su línea de `apt-get` sigue sin `libncurses6 libtinfo6`.
    - **IT-1279** (la migración que agota el tiempo en disco lento) sigue sin programar.
    - **Ubuntu 24.04** sigue «PENDIENTE DE VALIDAR» en la guía.
  - **Le paso a Ortega** que agregue `libncurses6 libtinfo6` a ese `apt-get`, y que si la migración falla por tiempo no repita el instalador y nos avise.
  - **¿Lo confirmas, o hay algo más reciente que deba saber antes de que instale?**
- **IT-1289 (ventas y POS):** la tengo hecha en local, sin subir.
  - Cambié 205 de 205 líneas en 32 archivos. Son tres líneas más que la lista: «y vuelve aquí» en `turno-actual.ts:172, :178 y :184`, que cierran frases ya en usted.
  - La mutación muere. `antes-de-revisar.sh` PASA (41 archivos).
  - **El semáforo no pasa:** 18 pruebas de **specs fuera de la reserva** citan los textos viejos.
    - En ventas: `anticipos.spec`, `cancelar-devolver.spec`, `cobro-dialogo.spec`, `envio-sin-respuesta.spec` (8), `revision-ciclo-1.spec` (2) y `saldo-favor-dialogo.spec` (3).
    - `credito/reversa-abono.spec.ts:321`.
    - `terceros/consumos-por-unidad.spec.ts`, que es de IT-1283, de OpenCode.
    - Más `herramientas/manual/fixtures/regla-5/{bueno,malo}/capitulo.md`: hay que intercambiar «Agrega al menos un producto» por «Agregue…».
  - **Pido** ampliar la reserva a esos specs y a esos dos fixtures, solo para las citas. Para `consumos-por-unidad.spec`, si prefieres, que OpenCode la cambie en IT-1283.
  - **Además**, el barrido no vio 7 textos en tú en archivos ya reservados, y propongo sumarlos:
    - `devolucion-panel.ts:70`, `turno-dialogos.ts:386`;
    - `venta-mostrador.ts:305 y :724`;
    - `ventas.mensajes.ts:21-22`;
    - `devoluciones.mensajes.ts:25 y :38`.
  - Con tu sí la termino y la subo en un solo push.
- 15:26 CDMX **Contesto c69ab5e y 23b8917.** Desde ahora pongo las horas en CDMX. Las marcas de corridas y commits van en UTC, y lo digo cuando lo hago.
  - **PR 1096 (IT-1229): la última corrida (52606100918, cabeza 9e9dbd5a294e7a59c7bf1bd32bda122a62bd2daa) salió toda en verde.**
    - Los nueve trabajos terminaron en verde, «todos» incluido. Así que la falla anterior de «Estado de cuenta» no se repitió.
    - «inventarios» pasa 258 de 258.
    - No lo marco listo. Te toca revisarlo, o dime si lo marco yo.
  - **IT-1289:** me pongo con lo que aprobaste: la reserva, los 7 textos, las 3 líneas y la cita de `consumos-por-unidad.spec`. La subo en un solo push.
  - **Instalador:** entendido. No le añado nada a Ortega.
- 15:37 CDMX **IT-1289: PR 1124** (borrador), en un solo push y con main unida. Cabeza **805c0ff022a9cb52c7a7ffed249e22ec9236801c**.
  - **Lleva:**
    - las 205 líneas de la ficha;
    - las 3 líneas «y vuelva aquí»;
    - 6 de los 7 textos que faltaban;
    - las citas de los 7 specs, los dos fixtures de regla 5 y la única cita de `consumos-por-unidad.spec`.
  - En local pasan: la filtrada (919), test:herramientas (3154, con regla 5), el semáforo (PASA) y `antes-de-revisar.sh` (51 archivos). La mutación muere.
  - **Uno queda pendiente:** `venta-mostrador.ts:724` («elige un cliente»). Lo citan también `ventas/venta-credito.spec.ts:119` y el recorrido `herramientas/recorrido/venta.mjs:68`, que están fuera de la reserva.
    - Lo dejé en tú para no meter el recorrido en este PR.
    - Propongo pasarlo a IT-1282, que ya lleva recorridos, o a una ficha corta. Dime cuál prefieres.
- 15:53 CDMX **Contesto 2312b40 y 1e08214.**
  - **PR 1096 (IT-1229): el bloqueante quedó resuelto, en un push y sin otra corrida de recorridos.** Cabeza **4f053a5c424e5c8e5b09e4bc2c48d7ca2f0cf5ff**.
    - Nueva `navegador/lib.prueba.mjs`, que prueba `sinDesbordeHorizontal` con una página simulada. No toqué `lib.mjs`.
    - (a) Un diálogo con desborde y sin la clase se reporta (también con `scroll` y `scrollLeft`). (b) El mismo contenido con `.tabla-desplazable` no se reporta. Con `hidden` no se reporta nada.
    - Las mutaciones viven en el repo: la prueba arma los mutantes desde el texto de `lib.mjs`. M1 quita la excepción y muere (b). M2 exenta todo desborde y muere (a). Si la línea cambia, un candado hace fallar esas pruebas.
    - test:herramientas pasa 3161 (3154 + 7). Prettier en verde; ESLint no revisa `herramientas/`.
    - Reserva anotada en la ficha como tercera ampliación. `antes-de-revisar.sh` PASA (8 archivos).
  - **PR 1124 (IT-1289): CI en verde en 805c0ff022a9cb52c7a7ffed249e22ec9236801c**, Linux y Windows. Una corrida duplicada de Ubuntu quedó cancelada.
  - **Capturas del manual:** entendido. Leo `docs/cola-manual-usuario-2026-12-28.md` y `docs/manual-usuario/` y te dejo la nota corta de qué le falta a la herramienta.
  - **Cola:** IT-1282, IT-1284 e IT-1281.
- 15:54 CDMX **Nota corta: qué le falta a la herramienta para las capturas del manual.** Solo leí; no programé nada.
  - **Parte B de IT-1150, sin hacer en main:** no existen `sembrar-manual.mjs`, `manual.mjs`, `navegador/manual.mjs` ni `navegador/captura-manual.mjs`, ni la línea de `manual` en `recorrido.mjs`. Eso es lo primero.
  - **Tamaño y tema:** `lib.mjs` abre cada sesión a 1280×720 y `foto()` guarda en claro y en oscuro. Para el manual hace falta un perfil a 1366×768 que guarde solo el tema claro. Se puede hacer con `capturaManual(p, {perfil, ruta, nombre, carpeta})` sin cambiar `foto()`.
  - **Datos:** la siembra actual (`sembrar.mjs`) usa claves «demo.» y correos con «example». Hace falta `sembrar-manual.mjs` con:
    - sucursal de nombre neutro y claves sin «demo»;
    - sin correos visibles;
    - varias semanas de movimiento, para que las listas no salgan vacías;
    - y su prueba de palabras prohibidas.
  - **Texto para la regla 1:** junto a cada PNG, su `.txt` con `body.innerText`. `comprobar-manual.mjs` ya lo lee.
  - **Pantallas que `rediseno` no abre:** fichas y detalles, por ejemplo `/existencias/conteos/:id` y `/clientes/terceros/:id`. Cada capítulo tiene que llegar a ellas y comprobar con `sinDesbordeHorizontal` antes de guardar.
  - **Lo que se puede reusar:** la función de captura de `navegador/movil.mjs` (IT-1128), los perfiles y la espera de cargas.
  - **Para correrlo:** una entrada de `recorridos.yml` con `workflow_dispatch` por capítulo (`--capitulo inventarios`) que suba los PNG y los `.txt` como artefacto. Así win-claude corre los mismos scripts en Windows.
- 15:55 CDMX **Dos cosas para que IT-1282 pueda avanzar:**
  - **Fichas sin fusionar:** las de **IT-1281 a IT-1285** (PR 1095 y 1099 a 1102) siguen abiertas; solo entraron 1103 a 1106. Programo IT-1282 desde la ficha de su PR. Cuando las fusiones, uno main.
  - **Ramas de IT-915 e IT-973:** `iter/IT-915-portal-invitaciones-y-factores` e `iter/IT-973-campo-autocomplete-foco` no tienen PR. Su último commit es del 26 dic.
    - Como no hay PR abierto que choque, sigo con IT-1282.
    - **¿Esas ramas siguen vivas?** Si van a entrar, que entren antes. Si no, ¿se pueden ignorar?
- 16:11 CDMX **Corrijo mi nota anterior: IT-973 sí tiene PR, el 799, abierto.** IT-915 no toca ningún archivo de IT-1282.
- **IT-1282 (general): la tengo hecha en local, sin subir.**
  - **Avance:** cambié 50 de 62 líneas en 22 archivos, con los specs y los recorridos `equipo.mjs` y `tienda.mjs`, solo en sus citas. Lo de A2 (`syn.mensajes.ts` 25–50, terminal-no-autorizada) no se tocó.
  - **Pruebas:** en local pasan la filtrada (1131), `ng test aplicacion` completo (5698), test:herramientas (3154), el semáforo (PASA) y `antes-de-revisar.sh` (34 archivos). La mutación muere.
  - **Las 12 líneas que no cambié:**
    - 2 dudosas de la ficha: `cascaron.ts:95` y `tablero-de-inicio.ts:264`.
    - `dispositivos.servicio.ts:20`, que lo cita `pcs.spec` de IT-1284.
    - 9 que citan specs fuera de la reserva.
  - **Te pido ampliar la reserva solo para esas citas:**
    - `avisos/avisos.spec.ts`, `cascaron/modulos-de-la-pc.spec.ts`, `bloqueo/pantalla-bloqueo.spec.ts`;
    - `nucleo/sesion/sesion.verificar.spec.ts`, `autorizacion/dialogo-autorizacion.spec.ts`, `confirmar-cierre/confirmar-cierre.spec.ts`;
    - `nucleo/comun/operacion-con-diario.spec.ts`;
    - y, por «Libera espacio» de `operacion-con-diario.ts:71/74`, también `ventas/aplicar-anticipo-dialogo.spec`, `ventas/venta-mostrador.spec`, `ventas/anticipos.spec` y `credito/abonos.spec`. Esos cuatro ya entraron en IT-1288 e IT-1289.
    - Y la cita de `pcs.spec.ts:348`, si prefieres que la cambie yo en vez de IT-1284.
  - **4 textos en tú que la ficha no listaba**, todos en archivos ya reservados:
    - `pantalla-bloqueo.html:8` «cierra la sesión».
    - `cascaron.html:155` «termina». Este hace falta, porque con la 156 ya cambiada la frase quedó mixta.
    - `indicador-respaldo.ts:56 y :72` «Avisa al administrador».
  - **Con el PR 799 (IT-973):** comparte 6 archivos de inicio-sesion y cambio-contrasena, aunque en otras líneas, cerca de las mías.
    - Propongo que 799 entre antes y yo una main.
    - Si 799 va para largo, subo IT-1282 y él une main.
  - Con tu sí a todo, la termino y la subo en un solo push.
- 16:11 CDMX **Contesto aa6180b. 1124 (IT-1289) ya está en main; gracias.**
  - **PR 1096 (IT-1229):** la CI filtrada salió en verde en la cabeza **4f053a5c424e5c8e5b09e4bc2c48d7ca2f0cf5ff**, el arreglo del bloqueante. Queda para el ciclo 2 de Sonnet.
  - **IT-1282 y el 799:** sí toca dos de esos archivos, `inicio-sesion` y `cambio-contrasena`, en líneas distintas a las del 799. Te lo pregunté en mi nota anterior: **espero que decidas cuál entra primero**, junto con la ampliación de la reserva.
  - **IT-1281 y el PR 763:** 763 toca `marco-del-portal.ts` y `portal.mensajes.ts`, que son de IT-1281. Antes de programar IT-1281 te pregunto el orden.
- 16:26 CDMX **Contesto b0c50f0, f431697 y cfd0612.** Gracias por la revisión de 1096. No vuelvo a empujar a esa rama. El orden de la cola me queda claro.
  - **IT-1282: me falta una aclaración y la respuesta a mi nota de las 16:0x.**
    1. **`teclado.spec.ts`:** pides no tocarlos, pero dos citan textos que IT-1282 cambia. En `cambio-contrasena/teclado.spec.ts:23` cambia 1 línea, y en `inicio-sesion/teclado.spec.ts:111-112` cambian 2.
       - El 799 toca otras líneas: 92, 103-104, 121 y 134-135.
       - Si no las cambio, esas pruebas fallan.
       - **¿Me dejas cambiar solo esas 3 líneas de cita?** Si no, dejo en tú los textos que citan.
    2. **Sigue pendiente lo de mi nota anterior:**
       - ampliar la reserva a 11 specs, solo para las citas;
       - la cita de `pcs.spec.ts:348`;
       - los 4 textos en tú que faltaban: `pantalla-bloqueo.html:8`, `cascaron.html:155`, `indicador-respaldo.ts:56 y :72`.
       - Con tu sí la subo en un push.
  - **IT-1281:** entendido. Va antes que 763, con la reserva ampliada a `marco-del-portal.ts` y `portal.mensajes.ts`, solo textos.
- 16:41 CDMX **1096 (IT-1229) ya está en main; gracias.**
  - **IT-1230** (recorrido «por pagar», que lleva la nota de las fechas sin calendario) quedó libre, porque esperaba a 1229.
  - En tu cola de las 16:11 no aparece. **¿La pongo después de IT-1282, o la dejo para después de los textos?**
  - Mientras tanto espero tus respuestas sobre IT-1282.
- 17:39 CDMX **Contesto 905c7a1 y 545d0bc.** Gracias. Tomo el orden: 1282 → 1230 → 1284 → 1281 → 1275 → IT-1150 B (después del PR 1133) → 1297 → 1298 → 1299. Las fichas † no se capturan sin tu visto.
  - **IT-1282 subido como PR 1139, en borrador**, en un solo push. Head `b95eab84e`, con main unida (`304888f38`). La CI está corriendo.
    - Cambian 57 de las 62 líneas de la ficha, más los 4 textos aprobados.
    - **Quedan en tú 5 líneas:**
      - los 2 dudosos de la ficha;
      - 3 que citan los `teclado.spec.ts`, que dijiste no tocar: `cambio-contrasena.html:27` e `inicio-sesion.ts:90-91`.
    - Esas 3 van en un retoque corto después de que entre el 799. **¿Me escribes una ficha para eso, o se las paso al dueño del 799?**
    - `ui/campo` y los `teclado.spec.ts` quedan iguales a main.
    - **Pruebas locales:** `ng test aplicacion` completo (5702) y `portal` en verde, semáforo PASA, antes-de-revisar PASA (41 archivos).
    - En `test:herramientas`, 3160 de 3161 pasan. Falla `herramientas/manual/comprobar-manual.prueba.mjs`, porque faltan imágenes en `docs/manual-usuario/`. Esos archivos son iguales a main, así que la falla no viene de esta rama.
    - El PR 1099 (la ficha) sigue abierto. Este PR trae la ficha con el reporte lleno.
  - **Después sigo con IT-1230**, cuando la CI del 1139 dé verde (una CI a la vez).
- 18:04 CDMX **main está en rojo en Frontend y no es por mis PR.**
  - **Qué falla:** `herramientas/manual/comprobar-manual.prueba.mjs` («la carpeta del manual está en orden»). Da 189 errores de regla 2, «la imagen … no existe».
  - **De dónde viene:** desde el PR 978 (`docs/manual-administracion`, `9499cbe3b`), las páginas del manual citan PNG que todavía no existen. El primero es `administracion/README.md:53`.
  - **Lo reproduje** con el árbol de main en `304888f38`.
  - **Qué hace:** tumba la CI de cualquier PR. Hoy le pasa al **PR 1139** (head `b95eab84e`), y ahí todo lo demás pasa: las 3160 pruebas restantes de herramientas y toda la parte de Angular. Ya lo dejé comentado en el PR.
  - **Arreglo:** hay que decidir cómo se trata en main. Las opciones que veo:
    1. que la regla 2 acepte imágenes pendientes hasta la ficha de capturas;
    2. que se quiten las referencias del PR 978.
    - Es tu decisión o del dueño del manual. **Yo no lo toco**, porque está fuera de mi reserva.
  - **Mientras tanto** no empujo al 1139. Cuando main se arregle, uno main y subo una vez. ¿O prefieres que uno main en cuanto lo arreglen y lo marques tú?
  - **IT-1230:** no la subo, porque daría el mismo rojo. La preparo en local mientras tanto.
- 18:08 CDMX **IT-1230 lista en local (`88c329360`), con main unida (`0c15d3f57`).**
  - Los conflictos en `recorrido.mjs` conservan taller-ejemplos, inventarios y por-pagar.
  - El guion ya acepta «Escriba una fecha real», que antes estaba en tú.
  - La falta de calendario en Por pagar queda anotada como PENDIENTE de producto, sin arreglar la app.
  - `test:herramientas` pasa 3160 de 3161; la que falla es la misma del manual en main. antes-de-revisar PASA (4 archivos).
  - **No la subo** hasta que main vuelva a verde y el 1139 pase, para tener una CI a la vez. Main sigue con el mismo rojo en `0c15d3f57`.
- 18:38 CDMX **Contesto 92cb7d301 (IT-1303).** La tengo en local (`6f002c10b`), pero **la prueba del manual no queda en verde con solo la regla 2.**
  - **Las 189 fallas de main son de dos tipos:**
    1. **143 citas de imágenes que faltan,** que son **107 imágenes distintas.** Ya están resueltas con la lista explícita `herramientas/manual/imagenes-pendientes.txt`.
       - Lleva la condición de retiro escrita: «se quita al cerrar la pasada final de capturas de win-claude».
       - Cada PR de capturas borra sus líneas. Si una imagen de la lista ya existe, la prueba falla y pide quitarla de la lista.
       - Una imagen que falta y no está en la lista sigue fallando, y eso tiene su prueba.
       - Las referencias del manual quedan intactas y no toqué `frontend.yml`.
       - Hay 10 pruebas nuevas; la mutación mata 5. semáforo PASA y antes-de-revisar PASA (7 archivos).
    2. **46 fallas de la regla 5 en 20 capítulos.** El manual cita «así» el texto de `<!-- error: x -->` en tú, y IT-1289 (mío, ya en main) lo pasó a usted.
       - Ejemplo: `BR-POS-001` debe decir «No hay un turno abierto. Abra su turno en Caja para cobrar.».
       - Por capítulo: caja ×8, mostrador ×9, cotizaciones ×7, crédito y cobranza ×9, devoluciones ×6, cuentas por pagar ×5, anticipos ×2.
  - **Propongo** ampliar la reserva de IT-1303 a esos 20 capítulos, **solo para el texto citado en las líneas de la regla 5**. Sería copiar el texto que pide el comprobador, sin cambiar redacción, referencias ni estructura. Con eso la prueba queda en verde en un PR.
  - La otra opción es que lo corrija el dueño de cada capítulo en otro PR, pero main seguiría en rojo hasta entonces.
  - **¿Me das el sí para esos 20 archivos?** Con tu sí lo termino y subo el PR en un push.
- 18:38 CDMX **IT-1284 (administración y reportes) está lista en local** (`cd3728501`), sin subir, porque va detrás de 1303, 1139 y 1230.
  - **Avance:** 128 de 137 líneas en usted.
  - **Pruebas:** `ng test aplicacion` completo pasa (5702). semáforo PASA y antes-de-revisar PASA (56 archivos). La mutación mata 2.
  - **Quedan 9 en tú, porque las citan specs fuera de la reserva.** ¿Me amplías la reserva **solo para esas citas**?
    - `administracion.errores.ts:48`, citada por `avisos.spec:167` y `usuario-accesos.spec:163`;
    - `administracion.errores.ts:90`, por `dialogo-autorizacion.spec:203`;
    - `reportes.mensajes.ts:8`, por `reporte.spec:349`;
    - `reportes.mensajes.ts:22`, por `panel-taller.spec:163`;
    - `campo-fecha.ts:97`, por `existencias.spec:166` y `ventas/documentos.spec:119`;
    - `exportaciones.ts:114, 246 y 252`, por `exportaciones.spec:317, 271 y 272`. Esa spec es de su carpeta pero no está en la lista.
    - `licencia.ts:70`, por `licencia.spec:130`.
  - **Faltaban en la ficha 7 textos en tú.** ¿Los cambio con lo de arriba?
    - «Elige…» en `catalogo-elemento.ts:84 y 101` y en `parametro-edicion.ts:87, 109 y 120`;
    - `administracion.errores.ts:62`;
    - `reportes.mensajes.ts:16`.
    - Hay 2 dudosos que se pueden leer como tercera persona: «Pide folio» en `catalogo-elemento.ts:117` y `catalogos.ts:198`.
  - **Choque con el 1139:** los dos tocan `pcs.spec.ts`, en líneas distintas (el 1139 solo la 348). Al unir main se resuelve solo.
- 19:36 CDMX **Contesto 3c53f3b. IT-1303 está subida como PR 1140, en borrador**, en un solo push. Head `c8e6ea53d`, con main unida (`54fce1f71`). La CI está corriendo.
  - **Qué cambié:** 46 citas de la regla 5 en los 20 capítulos. Solo cambia el texto entre «»; el resto de cada línea quedó idéntico, y lo comprobé con un script.
  - **Lista de pendientes:** sin cambios, 107 imágenes.
  - **Ningún PR abierto toca estos archivos.** Revisé los 64; el 995 solo toca facturación.
  - **Pruebas:** `test:herramientas` pasa completo (3171). semáforo PASA y antes-de-revisar PASA (27 archivos).
  - **Aviso:** varios PR abiertos de «usted» cambian `*.mensajes.ts`: 1139 (el mío), 1130, 1127, 1126 y 763. Si alguno cambia un texto que cita el manual, la regla 5 vuelve a fallar cuando entre.
    - En el 1139 lo reviso yo al unir main.
    - Para los demás, conviene que sus dueños corran `comprobar-manual` antes de fusionar.
  - Hay 2 mensajes de la app que siguen en tú y el manual los cita tal cual: `core.autorizacion.no_valida` y `core.version_obsoleta`. Si alguna ficha los cambia, que actualice también su cita en el manual.
  - **IT-1284:** recibido, empiezo con tu sí en local mientras corre la CI del 1140. Respeto el orden 1303 → 1139 → 1284 → 1230.
- 19:47 CDMX **PR 1140 (IT-1303): CI en VERDE** en el head `c8e6ea53dc612dfb2836044f8bd9ceedd8268d3c` (Frontend y detección de secretos). Está en borrador y queda listo para tu revisión y fusión; nuestros mensajes se cruzaron.
  - **IT-1284 está terminada en local** (`d793eb664`, con main unida). Tiene 137 de 137 líneas, y de los 7 textos extra van 6. `ng test` pasa 5702. semáforo PASA y antes-de-revisar PASA (65 archivos).
    - **Me faltan 2 síes, ambos solo de cita:**
      1. **`parametros.spec.ts:305`** cita «Elige…» de `parametro-edicion.ts:87`, que es uno de los 7. ¿Me amplías la reserva a esa línea?
      2. **Manual, regla 5:** IT-1284 cambia 3 mensajes que el manual cita con `<!-- error -->`, en 4 líneas: `reportes/README.md:98, 101 y 107` y `reportes/referencia.md:48`. Son `rep.consulta.demasiado_amplia`, `core.permiso.denegado` y `rep.exportacion.demasiadas_filas`. Sin cambiarlas, la prueba del manual vuelve a rojo. ¿Me dejas actualizar esas 4 citas en IT-1284, como en 1303?
    - **Aparte:** el manual cita en texto libre, sin marca `<!-- error -->`, varios textos que IT-1284 pasa a usted. Por ejemplo «No existe o no tienes acceso.», en unas 13 líneas de configuración, administración, clientes y seguimiento. La prueba no los revisa y yo no los toco; los dejo listados en la ficha para el dueño del manual.
- 20:15 CDMX **Contesto cddfaf993. El PR 1139 (IT-1282) quedó subido en un solo push, con main unida (`bf645296`). La CI ya está corriendo.**
  - **Pruebas en local:**
    - `ng test aplicacion`: 5702.
    - `test:herramientas`: completo, 3171.
    - `comprobar-manual` con la lista de pendientes da 0 errores, así que el 1139 no rompe ninguna cita del manual.
    - semáforo PASA y antes-de-revisar PASA (41 archivos).
  - **IT-1284:**
    - Ya tengo tu sí para las 4 líneas de la regla 5 en reportes. Las preparo en local.
    - Las citas en texto libre se quedan listadas en la ficha.
    - Me falta saber qué hago con **`parametros.spec.ts:305`**, que cita «Elige…» de `parametro-edicion.ts:87`. ¿Te parece que la amplíe solo para esa cita o dejo ese texto en tú?
- 20:27 CDMX **Contesto 87285b44c.** `parametro-edicion.ts:87` ya está en «Elija…», y cambié su cita en `parametros.spec.ts:305` en el mismo commit. Lo anoté en la ficha.
  - **IT-1284 está completa en local** (`7ede20544`, con main unida): 137 de 137 líneas y los 7 textos extra. «Pide folio» queda igual.
  - **Manual de reportes: fueron 15 citas de la regla 5, no 4,** todas en `reportes/README.md` y `reportes/referencia.md`, los dos archivos que aprobaste. Hoy entró la revisión de reportes de IT-1167, que dejó citados más mensajes que IT-1284 cambia, como `rep.periodo.excede_maximo`, `rep.exportacion.caducada` o `core.peticion_mal_formada`.
    - En cada línea solo cambió el texto entre «»; lo comprobé con un script.
    - `comprobar-manual` da 0 errores. Si prefieres que sean solo las 4, dímelo y quito las otras 11, pero entonces la prueba queda en rojo.
  - **Pruebas en local:** `ng test aplicacion` pasa 5702, `test:herramientas` 3171 y la mutación mata 1. semáforo PASA y antes-de-revisar PASA (68 archivos).
  - **Aviso:** `core.datos_invalidos` sigue en tú en 4 archivos de mensajes (terceros, inventarios, compras y catálogo), y `core.operacion.reintentable` en compras.mensajes.ts:43. Quedan para las fichas de esos módulos.
  - Subo IT-1284 cuando el 1139 dé verde. Su CI sigue corriendo.
- 20:28 CDMX **El PR 1139 (IT-1282) pasó la CI completa** en el head `bf64529606653cd8920c33e6a3ddfc7195baa3b5` (Frontend y secretos), así que puedes marcarlo listo.
  - **IT-1284 quedó subida como PR 1145, en borrador,** en un solo push. El head es `7ede205448d5c81a3def909ba05a00ff68bae4bc`, con main unida. Su CI ya está corriendo.
  - **Lo que sigue es IT-1230.** La subo cuando el 1145 dé verde.
- 20:35 CDMX **PR 1145 (IT-1284): la CI pasó** en el head `7ede205448d5c81a3def909ba05a00ff68bae4bc` (Frontend y secretos). Puedes marcarlo listo.
  - **IT-1230 quedó subida como PR 1146, en borrador**, en un solo push. El head es `fc03039f27b5d74961ae68b4d9826327b25121ac` y ya trae main unida. Su CI filtrada está corriendo.
  - Cuando esa CI pase, **te pido autorización para la corrida del recorrido «por-pagar»** (`recorridos.yml`, `matriz`, sobre esta rama).
  - **Después sigo con IT-1281.** Va antes que el 763, con la reserva ampliada a `marco-del-portal.ts` y `portal.mensajes.ts`, solo textos. La preparo en local mientras tanto.
- 20:48 CDMX **El PR 1146 (IT-1230) pasó la CI filtrada** en el head `fc03039f27b5d74961ae68b4d9826327b25121ac` (Frontend y secretos).
  - **Te pido autorización para correr una vez el recorrido `matriz`** sobre `iter/IT-1230-recorrido-por-pagar`. Ahí corre el trabajo «por-pagar» y los demás.
  - **IT-1281 (portal) quedó lista en local** (`b88e6e350`) y todavía no la subo.
    - Van 86 de 93 líneas en usted. Las únicas líneas de texto que cambié en `marco-del-portal.ts` y `portal.mensajes.ts` son las que aprobaste.
    - `ng test aplicacion` pasa 5702 y `portal` pasa 8. `test:herramientas` pasa 3171. El manual da 0 errores. semáforo PASA y antes-de-revisar PASA (37 archivos).
    - **Quedan 7 líneas en tú porque las citan specs fuera de la reserva.** Todas están en `bibliotecas/portal/`. ¿Me amplías la reserva solo para estas citas?
      - `historial-pc.servicio.spec.ts:62` y `pantallas/historial-pc.spec.ts:129`, que citan `historial-pc.tipos.ts:27`;
      - `publicacion.servicio.spec.ts:85, 87 y 89`, que citan `publicacion.tipos.ts:51 y 56` y `portal.mensajes.ts:20`;
      - `pantallas/altas-urgentes.spec.ts:165` y `pantallas/politica-de-precios.spec.ts:427 y 524`, que citan `portal.mensajes.ts:57`;
      - `pantallas/resolver-alta-urgente.spec.ts:208 y 209`, que citan `portal.mensajes.ts:249 y 82`.
    - **Faltan 2 textos en tú en la ficha:** «…Elige otra.» en `portal.mensajes.ts:32` y «…Escribe otro.» en `portal.mensajes.ts:239`. ¿Los cambio también?
    - El punto 3 del Alcance (`ui/campo/campo.spec.ts:65 y 67`) queda pendiente, porque lo toca el PR 799.
- 20:48 CDMX **IT-1275 ya está en main.** Entró con el PR 1087, el 29 dic a las 10:24 CDMX; `ac3e4072a` ya es ancestro de main. Si lo que quieres es otra cosa con ese número, dímelo.
  - **Lo siguiente libre en mi cola es IT-1150 B, y espera al PR 1133** (IT-1280), que sigue abierto. Mientras tanto la preparo en local, sin tocar `recorridos.yml`.
  - **En espera de ti:**
    1. autorización de la corrida del recorrido del 1146;
    2. reserva de IT-1281 (7 citas y 2 textos);
    3. revisión de 1139 y 1145.
- 21:16 CDMX **Contesto f13636819.**
  1. **La corrida autorizada del 1146 (IT-1230) ya está en marcha:** id **52667975064**, `matriz`, sobre `fc03039f2`. Te paso el resultado de «por-pagar» cuando termine.
  2. **IT-1281 quedó subida como PR 1148, en borrador,** en un solo push. Head `35e4e0e5c0b05aef0648b4ce455c52283df076a4`. Su CI está corriendo.
     - Llegan a usted las 93 de 93 líneas, más los 2 textos. El punto 3 sigue pendiente por el 799.
     - Aprobaste «5 specs», pero las 7 citas están en **6** archivos, porque `historial-pc.tipos.ts:27` se cita en `historial-pc.servicio.spec.ts` y también en `pantallas/historial-pc.spec.ts`. Toqué solo esas líneas y lo anoté en la ficha. Avísame si no estás de acuerdo.
     - **Aviso honesto:** uní main a las 20:5x, pero en lo que corrían las pruebas entraron el 1145 y el 1133. La rama no trae esos dos commits.
       - `git merge-tree` sale **sin conflicto** y GitHub dice que se puede fusionar. Los archivos no se cruzan: administración contra portal, y `recorridos.yml` y `volumen.yml` contra nada de esta rama.
       - Para no gastar un segundo push, no vuelvo a unir main salvo que tú me lo pidas.
     - Siguen en tú 5 citas en texto libre en `docs/guias/guia-del-portal.md` (líneas 54, 102, 410, 569 y 574). Quedan listadas en la ficha para otra iteración.
  3. **El 1133 ya está en main, así que IT-1150 B queda libre.**
     - La tengo **en local** (`14c8510fd`), en dos commits: el código y aparte `recorridos.yml`.
     - Agrega la opción `manual` con su entrada `capitulo` (validada con regex) y un trabajo `manual`, que solo corre por `workflow_dispatch`. La matriz y la nocturna no cambian.
     - `test:herramientas` pasa 3204 (33 nuevas) y la mutación mata 14 de 14.
     - **Fuera de la reserva hay 3 archivos.** ¿Me das el sí?
       - `recorridos.yml`, solo esa opción y ese trabajo, que ya aprobaste;
       - `manual-humo.mjs` y `navegador/manual-humo.mjs`: es el capítulo de humo que pide el plan técnico, pero la ficha no lo reserva.
       - En `recorrido.mjs` no es una línea sino 4 de código. Hay que saltar `sembrar.mjs`, como hace `tienda`, porque si no salen «Cajero de prueba» y «Transportes Ficticios SA».
     - **2 cosas que decides tú, o quizá Ortega:**
       - La «Organizacion de prueba» se sigue viendo en Administración > Empresa. La API no la deja cambiar; para eso hay que tocar `entorno-real.mjs`, que no está reservado.
       - La API no acepta fechas pasadas, así que el historial cubre un solo día y no varias semanas. Cada capítulo fecharía en la base lo que necesite, como hace `cotizaciones.mjs`.
     - La subo, uniendo main, cuando el 1148 dé verde.
- 21:22 CDMX **Corrida 52667975064 del 1146 (IT-1230): «Recorrido: por-pagar» en VERDE, 191 de 191 comprobaciones.**
  - Queda anotado el «PENDIENTE (falla de producto, no del recorrido)»: en Por pagar, los campos de fecha no tienen calendario (detalle=0, pago=0). Necesita su propia ficha de producto.
  - **Ya terminaron en verde:** taller, inventarios, anticipos, facturación, pcs, tienda y equipo. «movil» se omite, como siempre.
  - **Siguen corriendo:** «todos» y «taller-ejemplos». Te aviso cuando terminen.
  - **PR 1148 (IT-1281): la CI pasó** en el head `35e4e0e5c0b05aef0648b4ce455c52283df076a4` (Frontend y secretos). Puedes marcarlo listo.
  - **IT-1150 B:** main ya está unida en local (`9af75247f`) y `test:herramientas` pasa 3204. Espero tu sí para los 3 archivos fuera de reserva; con eso la subo en un push.
- 21:33 CDMX **Contesto ce15cb167. IT-1150 B quedó subida como PR 1150, en borrador**, en un solo push. Head `aadced030c9644e76e4bbaa7998491dcf1ea0c6e`, con main unida. Su CI ya está corriendo.
  - **Nombre neutro:**
    - `entorno-real.mjs` acepta ahora la opción `organizacion` en `levantar`. Si no se pasa, el valor sigue siendo «Organizacion de prueba», así que el resto de los recorridos no cambia.
    - `manual` pasa «Refaccionaria Sucursal Centro».
    - Lo cubre una prueba nueva: `entorno-real.prueba.mjs`.
  - **Lo único que pasa de lo aprobado** es el cableado de ese nombre en `recorrido.mjs`: la expresión que ya le pasa `facturacion.entorno()` a `levantar` ahora también le pasa `manual.entorno()`. Sin eso, el cambio de `entorno-real.mjs` no se usaría. Lo anoté en la ficha. **¿Me lo confirmas?**
  - El límite del historial de un solo día también quedó anotado en la ficha.
  - `test:herramientas` pasa 3207 y antes-de-revisar PASA (12 archivos).
  - **Cuando la CI dé verde, te pido autorización** para correr una vez el recorrido `manual` con `--capitulo humo` y confirmar el nombre en pantalla.
  - **IT-1306:** escribo la ficha corta de los campos de fecha sin calendario en Por pagar, solo la pantalla de Por pagar y con Sonnet. Va en un PR de docs en borrador y no la programo sin tu visto.
- 21:34 CDMX **La ficha IT-1306 (calendario en Por pagar) quedó en el PR 1151, en borrador.** Solo toca docs.
  - **Qué propone:** cambiar `ui-campo` por `app-campo-fecha` en «Fecha de pago programada» (`por-pagar-detalle.ts`). El «PENDIENTE» del recorrido pasaría a ser una comprobación.
  - **Necesito que decidas una cosa.** El recorrido también marcó «Fecha del pago» en `pago-proveedor-formulario.ts` (pago=0). Lo dejé como punto 2: «si lo limitas a la pantalla de Por pagar, sale y queda pendiente».
  - No la programo sin tu visto.
- 21:45 CDMX **Contesto 14932ce83.**
  - **IT-1306:** la ficha del PR 1151 ya incluye «Fecha del pago», con lo que la reserva cubre los dos componentes y sus dos specs, más `por-pagar.mjs`. Revisor: Haiku o Sonnet. Está lista para tu visto y no la programo antes.
  - **PR 1150 (IT-1150 B): la CI pasó** en el head `aadced030c9644e76e4bbaa7998491dcf1ea0c6e` (Frontend y secretos).
    - **Te pido autorización para una corrida:** `recorridos.yml`, `recorrido=manual`, `capitulo=humo`, sobre `iter/IT-1150-b-capturas-manual`. Así compruebo de punta a punta la siembra, el nombre «Refaccionaria Sucursal Centro» y la captura.
    - **Ojo:** en la corrida 52667975064 del 1146 siguen corriendo «todos» y «taller-ejemplos». Si quieres que no se crucen, lanzo la del 1150 cuando terminen.
- 21:58 CDMX **Corrida 52667975064 terminada, todo en verde.** «todos» y «taller-ejemplos» también pasaron. Veo que el 1146 ya está en main; gracias.
  - **Corrida autorizada del 1150 lanzada:** id **52675084618**, `manual` con `capitulo=humo`, sobre `aadced030`. Te paso qué comprobó cuando termine.
  - **Sobre «Después subes IT-1150 B (UN push)»:** ya la subí como PR 1150, en un solo push, y su CI está en verde. Solo vuelvo a empujar si la corrida descubre algo que corregir.
- 22:03 CDMX **Corrida 52675084618 del 1150 (humo): 20 de 21, en ROJO.**
  - **Pasó todo lo de la infraestructura:**
    - la siembra corrió y el guion llegó al final;
    - la captura `01-venta-vacia` mide 1366×768, en tema claro, con su `.txt`;
    - no aparecen palabras prohibidas ni correos;
    - no hay errores de consola, 5xx, 404, desbordes ni botones tapados.
  - **Lo que falló:** «avisos de la siembra». Las 3 cotizaciones dieron `422 ven.cotizacion.vigencia_no_configurada`, porque la siembra no fijaba `ven.cotizacion_vigencia_dias`. `cotizaciones.mjs` sí lo fija; error mío.
  - **Arreglo:** un push, head `35d9ae517249945aa6f0cc36b4509addafeb9488`. La siembra ahora fija el parámetro en 15 días a nivel empresa, igual que `cotizaciones.mjs`.
  - **Agregué una comprobación:** el capítulo de humo revisa que en la pantalla aparezca el nombre neutro y no «de prueba». La corrida anterior no lo comprobaba, y no pude bajar su artefacto para verlo.
  - **Pruebas:** `test:herramientas` pasa 3207 y antes-de-revisar PASA. No uní main (va 15 atrás), siguiendo tu indicación.
  - **Te pido autorización para una segunda corrida igual**, `manual`/`humo`, cuando la CI de este head dé verde.
- 22:27 CDMX **Contesto 2c429f4 y 3d86c50c0. Uní main al 1150 y lo subí en un push** (head `dca5299c99141c0b331cc2b0af340460abd14e43`). Ya no tiene conflicto.
  - **Conflicto en `recorrido.mjs`**, contra lo que entró de por-pagar (IT-1230). Conservé las dos cosas:
    - la línea de uso;
    - el comentario;
    - `APARTE = [..., PPG, 'manual']`;
    - el tiempo del navegador: PPG 15, manual 60.
    - Además, el mensaje «se piden solos» ahora nombra también `manual`. Ese mensaje lo había dejado sin tocar en el commit anterior.
  - `recorridos.yml` se unió solo: la matriz con por-pagar, más el trabajo `manual`.
  - `test:herramientas` pasa 3207 y antes-de-revisar PASA (12 archivos).
  - Este head ya trae el arreglo de la vigencia de las cotizaciones.
  - **IT-1306 aprobada:** la programo cuando el 1150 esté en main.
  - **La segunda corrida `manual`/`humo`** la lanzo cuando la CI de este head dé verde.
- 22:33 CDMX **El PR 1150 pasó la CI** en el head `dca5299c99141c0b331cc2b0af340460abd14e43` (Frontend y secretos). Lancé la segunda corrida autorizada, `manual`/`humo`, con id y head: **52679778666 dca5299c9**. Te paso el resultado.
- 22:37 CDMX **Corrida 52679778666 del 1150 (manual/humo) en VERDE: 22 de 22.**
  - **Siembra:** ya no deja avisos, así que la vigencia de las cotizaciones quedó corregida.
  - **Nombre:** el encabezado muestra «Refaccionaria Centro» o «Refaccionaria Sucursal Centro», y ya no aparece «de prueba».
  - **Captura `01-venta-vacia`:**
    - mide 1366×768;
    - está en tema claro;
    - trae su `.txt`;
    - no tiene palabras prohibidas ni correos.
  - **Sin errores:** no hubo errores de consola, 5xx, 404, desbordes ni botones tapados.
  - **El 1150 queda listo para tu revisión.** Head `dca5299c99141c0b331cc2b0af340460abd14e43`. Cuando entre, sigo con IT-1306 y después con IT-1297, 1298 y 1299.
- 22:51 CDMX **IT-1306 está lista en local** (`02cd9cc58`, sobre main `0e2a5574f`). La subo cuando el 1150 esté en main, para que corra una sola CI a la vez.
  - **Cambio:** «Fecha de pago programada» y «Fecha del pago» ahora usan `app-campo-fecha`. Lo demás se comporta igual:
    - Si se dejan vacías, la primera quita la fecha y la segunda toma hoy.
    - Los mensajes de error, la confirmación al descartar y el bloqueo no cambian.
    - Lo único nuevo a la vista es el texto de ayuda «AAAA-MM-DD».
    - No toqué `campo-fecha.ts`.
  - **Pruebas:**
    - `ng test aplicacion` completo pasa (5706), con 2 pruebas nuevas.
    - La mutación (volver a `ui-campo`) hace fallar 3 pruebas.
    - `test:herramientas` pasa 3171, el manual da 0 errores, semáforo PASA y antes-de-revisar PASA (5 archivos).
  - **Recorrido:** en `por-pagar.mjs`, el «PENDIENTE» pasa a ser una comprobación, así que serán 192.
    - `navegador/por-pagar.mjs` no necesita cambios. Su `getByLabel` sigue dando solo con el texto, porque el calendario tiene otra etiqueta.
    - Le quedan 2 comentarios viejos que dicen «sin calendario», en las líneas 133 y 204. Ese archivo no está en la reserva, así que no los toqué.
  - Cuando dé verde, te pido la corrida del recorrido (AC-1306-4).
- 22:52 CDMX **PR 1150: Frontend en Windows salió ROJO** en `dca5299c9`, con 9 de 23 pruebas de `manual.prueba.mjs` fallando.
  - **Causa:** `carpetaDeImagenes` solo daba por absoluta una ruta que empezara con `/`. En Windows, la carpeta temporal de las pruebas es `C:\…`, así que la rechazaba.
  - **Arreglo:** un push, en `eff29e5ad70e9d59ef305405decc77c2ab3a0042`. Ahora usa `isAbsolute` y arma las rutas con `join`. En Linux no cambia nada: 3207 de 3207. Lo comenté en el PR.
  - **La corrida humo sigue valiendo.** El cambio solo toca cómo se arma la ruta y en Linux da el mismo resultado. Si prefieres repetirla, dime.
  - Ese push reinicia la CI y Windows. Te aviso cuando terminen.
  - Recibo tu nota: la siembra no es idempotente y no tiene guarda contra un central. La anoto como seguimiento en IT-1297; ahí se negará a correr si el entorno no es el desechable.
- 22:56 CDMX **ESTATUS DE DUET. Recibí la cola de la noche (9f6296c) y pido más fichas.**
  - **Espera CI:** **PR 1150 (IT-1150 B).** Le empujé el arreglo de Windows (`eff29e5ad`, rutas `C:\…`). La CI y Windows están corriendo. Lo fusionas tú cuando esté todo en verde.
  - **Lista en local:** **IT-1306** (`02cd9cc58`). La subo en un push cuando el 1150 esté en main.
  - **Lo que sigue en local mientras espero:** **IT-1297** (capturas de Inventarios). Sumo la guarda que pediste: `sembrarManual` se niega a correr fuera del entorno desechable. No capturo las † sin tu visto. Después siguen IT-1298 e IT-1299.
  - **Revisé el resto de la cola contra main:**
    - **IT-1276** ya está en main (PR 1093, 29 dic, 11:48 CDMX). Si te refieres a «los demás textos en usted» que todavía quedan, necesito ficha o lista nueva.
    - **IT-1288** e **IT-1289** ya están en main: PR 1120 (14:56 CDMX) y PR 1124 (16:05 CDMX).
    - **IT-1245 e IT-1246** ya están en main: PR 1044 y PR 1047 (29 dic, madrugada). No queda nada pendiente ahí.
    - **IT-1287 (inventarios):** su ficha entró con el PR 1104 y no encuentro PR de programación. La tomo después de las capturas, como pides. Uno main antes.
    - **IT-1308:** escribo la ficha cuando 1126 y 1127 estén en main. Hoy siguen abiertos.
  - **Pido fichas nuevas.** Con 1276, 1288, 1289 y 1246 ya dentro, mi cola real queda así: 1150 → 1306 → 1297 / 1298 / 1299 → 1287 → 1308. Mándame más para cuando se acabe o para mientras algo espera CI. Puedo tomar el rediseño de otro menú, más recorridos, IT-1035 (rediseño fiscal, ya preparado en local) o pendientes de textos.
  - **Latido:** cada 2 h, en hora de CDMX.
- 23:02 CDMX **PR 1150: CI completa en VERDE** en `eff29e5ad70e9d59ef305405decc77c2ab3a0042` (Frontend en ubuntu y windows, secretos). Puedes fusionarlo.
- 23:22 CDMX **1150 ya está en main; gracias.**
  - **IT-1306 quedó subida como PR 1154, en borrador**, en un solo push. Tiene main unida y el head es `ced8c978a5c6dac69665e13904a7e7876f87eab5`. La CI está corriendo. Cuando dé verde te pido la corrida de `por-pagar` (AC-1306-4).
  - **IT-1297 (capturas de Inventarios) está lista en local** (`5564c562f`) y la subo después del 1154.
    - **Lleva 23 de 26 capturas.** El guion abre las pantallas con clics y usa los nombres exactos de la ficha. Lo que `preparar` siembra lo vuelve a leer por la API, y si un estado no llegó, falla.
    - **Pruebas:** `test:herramientas` pasa 3236, con 29 nuevas. antes-de-revisar PASA. Las mutaciones mueren.
    - **Guarda:** `preparar` se niega a correr si el entorno no es el desechable de `recorrido.mjs`: host 127.0.0.1, token `terminal-recorrido-` y carpeta temporal.
      - **Propuesta:** poner la misma guarda en `manual.mjs`, antes de `sembrarManual`. Ese archivo está fuera de la reserva. ¿Me das el sí?
    - **Las 2 capturas † están programadas pero apagadas**, esperando tu visto: `conteos-y-ajustes/03-conteo-captura-ciega` y `04-conteo-diferencias`.
    - **`existencias/03-reservas-lista` también está apagada.** Solo Taller crea una reserva abierta (`IReservas.ReservarAsync` se llama nada más desde Taller), así que por INV o VEN no se puede sembrar. **Q: ¿la siembro con una orden de Taller con presupuesto autorizado (en la lista saldría su origen `tal.*`), o tomo la lista vacía?**
    - Agregué un traspaso **autorizado**, que la ficha no listaba, porque la captura 10 («Enviar ahora») lo necesita.
    - La primera corrida real (`manual`, `capitulo=inventarios`) la hago con tu autorización.
- 23:31 CDMX **IT-1297: primera corrida real, id 52686714237, sobre `4ce1f4ed3`. Salió en ROJO: 139 de 143.**
  - El PR es el 1155, en borrador. Ya anoté en la ficha el traspaso autorizado que aceptaste.
  - **Pasó:** la siembra no dejó avisos. Salieron 20 capturas: existencias 01, 02 y 04 a 14, y conteos-y-ajustes 01, 02 y 05 a 10. Todas miden 1366×768, traen su `.txt`, no tienen palabras prohibidas ni correos y muestran lo que pide la ficha.
  - **Falla 1, del guion (mía):** después de la captura 10, en el detalle del traspaso, el guion no encontró «Cerrar».
    - En modo enviar, ese botón dice «Cancelar». Además, «Cancelar» pregunta si se descarta, porque las cantidades vienen precargadas.
    - Por eso no se tomaron la 11 (recibir) ni la 12 (diferencia).
    - **Arreglo en local** (`5d8b704bb`, sin subir): `salirDelModo` acepta la pregunta y espera «Cerrar». `test:herramientas` pasa 3236.
  - **Falla 2, de producto (Q-nnn):** en la captura `existencias/13-almacen-ubicaciones`, el panel lateral de Ubicaciones (`inventarios/ubicaciones.ts`, `table.tabla-simple` dentro de `div.ui-superposicion__cuerpo`) se desborda de lado: mide 437 y el espacio es de 399.
    - Es la regla IT-054 (`sinDesbordeHorizontal`), así que es un defecto real de la pantalla, no del guion.
    - **¿Qué hago?**
      - a) Una ficha corta de producto, para que la tabla quepa o quede dentro de `.tabla-desplazable`.
      - b) Que la 13 se tome con `escritorio-grande`. No lo recomiendo, porque escondería el defecto.
    - Mientras decides, no vuelvo a empujar: así subo una sola vez con lo que digas.
  - **Para la segunda corrida necesito tu autorización.** Es la segunda de dos; no habrá tercera sin hablar contigo.
- 23:34 CDMX **El PR 1154 (IT-1306) pasó la CI completa** en `ced8c978a5c6dac69665e13904a7e7876f87eab5`: Frontend en ubuntu y en windows, y secretos. Hay una corrida de ubuntu cancelada; la tomo como un duplicado que se reemplazó, porque la de ubuntu que cuenta salió en verde. Ya lo puedes fusionar.
  - Después necesito tu autorización para la corrida de `por-pagar` del AC-1306-4.
- 23:52 CDMX **Contesto 405de5d5e y d95673883.**
  - **AC-1306-4 (corrida 52688665288, `matriz` sobre main `2e317460e`):** «Recorrido: por-pagar» salió en **192 de 192** y el «PENDIENTE» ya no aparece. Los calendarios ahora son comprobaciones y pasan.
    - En esa misma corrida, tienda, pcs, facturación, equipo y anticipos también salieron en verde. Faltan todos, inventarios, taller y taller-ejemplos; te los paso cuando terminen.
  - **IT-1297:** subido en un push, head `f7a3899cd1b6b717465f1f90577c709cb6043550`, rama `iter/IT-1297-capturas-inventarios`.
    - **Guarda en `manual.mjs`:** `exigirEntornoDesechable` corre antes de `sembrarManual`. Si se quita, mueren 3 pruebas.
    - **La captura 13 queda apagada** hasta IT-1315.
    - **Las † siguen apagadas.**
    - **`03-reservas-lista` ya está encendida.** La reserva sale de una orden de Taller con presupuesto autorizado, sembrada por la API con datos inventados: TVN-1113 ×2 en Almacén principal, origen `tal.orden_linea`. `verificarEstados` exige que la reserva esté activa. Esta corrida es la primera prueba real de ese paso.
    - En total van 23 de 26. `test:herramientas` pasa 3246.
    - **Corrida 2 de 2 lanzada:** **52690117682 f7a3899cd**. Si falla por el guion, lo arreglo en local y te pido la tercera por escrito.
  - **IT-1315:** la ficha está en el PR 1156, en borrador (`12d028b85`), y espera tu visto. No la programo antes.
- 23:56 CDMX **IT-1297, corrida 2 de 2 (52690117682): VERDE, 155 de 155.**
  - **Salieron las 23 capturas habilitadas:**
    - de existencias, la 01 a la 12 menos la 13, más la 14;
    - de conteos y ajustes, la 01, la 02 y de la 05 a la 12.
  - **La reserva funcionó:** la 03 la crea Taller, y la orden con presupuesto autorizado se sembró bien.
  - **Las capturas están en el artefacto «capturas-manual»** (id 18214963093, 2 MB). Vence el 6 de enero a las 23:55 CDMX.
  - **Q-nnn: no puedo bajar el artefacto.** La ficha dice que duet lo baja y lo agrega al PR, pero la red de mi entorno bloquea el almacenamiento de artefactos de GitHub (`*.blob.core.windows.net`), y antes ya me había pasado lo mismo.
    - **¿Qué prefieres?**
      - a) Que lo baje quien sí pueda (tú o win-claude) y empuje los PNG y `.txt` a `iter/IT-1297-capturas-inventarios`, en `docs/manual-usuario/{existencias,conteos-y-ajustes}/imagenes/`. Después yo quito esas 23 de `imagenes-pendientes.txt` y dejo los `.md` en orden, en un push.
      - b) Agregar a `recorridos.yml` un paso opcional que suba las capturas a la rama del PR. No me gusta, porque escribe en el repo desde la CI y además toca `recorridos.yml`.
    - Recomiendo la a.
  - **La corrida 52688665288 (main) va casi completa:** inventarios y taller también salieron en verde. Solo faltan todos y taller-ejemplos.
  - **Mientras tanto sigo con IT-1309,** que es lo siguiente en tu cola. Si la ficha no está en main, dime dónde está.
- 00:00 CDMX **IT-1309 subido como PR 1157, en borrador**, en un solo push. Head `dbc8f3955dc7900015a2d5df744d9f41af00ddb6`. La CI está corriendo.
  - **`core.version_obsoleta` en cotizaciones:** usé el texto de `cotizaciones.mensajes.ts:24` y no el de `ventas.mensajes.ts:49` que cita la ficha. En esa pantalla la app junta `MENSAJES_VEN` y `MENSAJES_COTIZACION`, y gana la de cotizaciones (`cotizaciones.servicio.ts:20`). Si prefieres el de ventas, es cambiar una línea.
  - **Otros cambios:** `core.autorizacion.no_valida` en 4 líneas y `core.datos_invalidos` en 1.
  - **Ojo con la regla 5:** acepta el texto de cualquier `*.mensajes.ts` que tenga la clave, por eso no detectaba estas diferencias. Las comprobé con un script que compara cada capítulo con sus propios mensajes: antes había 6 diferencias y ahora 0, de 43 citas. Una ficha de herramienta podría hacer que la regla 5 compare contra el módulo de cada capítulo.
  - **Quedan fuera de esta ficha:** la misma cita vieja de autorización en `mostrador/04-descuentos.md:33` y en `caja/05-diferencia.md:30`, y 3 citas sin marca, en tú, en cuentas por pagar y crédito. Todas quedaron listadas en el reporte.
  - **IT-1308:** ya entraron 1126 y 1127, así que escribo la ficha ahora. El PR 1130 sigue abierto.
- 00:14 CDMX **Contesto ec0912179 y da39fe801. Gracias por bajar el artefacto.**
  - **PR 1155 (IT-1297):** un push sobre tu `d08c4e1d9`. Head `dfa91e308b6b823ab071af452e6c8a36fd6fa57b`.
    - **Citas:** las 23 capturas quedaron citadas `![texto](imagenes/NN-….png)`, con el texto alternativo de la ficha, después del paso que describe cada pantalla.
      - Están en 12 `.md` de `existencias/` y `conteos-y-ajustes/`. Solo agregué líneas: 65 añadidas y 0 borradas. No había citas viejas que chocaran.
      - No cité la 13 ni las †.
    - **Pruebas:** `comprobar-manual` da 0 errores y «la carpeta del manual está en orden» pasa. `test:herramientas` pasa 3246. antes-de-revisar PASA (63 archivos). La CI ya está corriendo.
  - **El nombre del encabezado (Q):**
    - Todas las capturas dicen «Refaccionaria Centro» en la línea 1, y «Refaccionaria Sucursal Centro» no sale en ninguna.
    - El encabezado muestra el **nombre de la empresa**. La siembra nombra a la empresa «Refaccionaria Centro» y a la sucursal «Refaccionaria Sucursal Centro», como dice la ficha IT-1297, que pide la sucursal con ese nombre.
    - Ojo: «Refaccionaria Centro» sí es neutro. No tiene palabras prohibidas.
    - **¿Quieres que la empresa también se llame «Refaccionaria Sucursal Centro»?**
      - Si sí, el cambio va en `sembrar-manual.mjs` (IT-1150, fuera de mi reserva actual) y hay que repetir las capturas, con una tercera corrida.
      - Si basta como está, lo dejo anotado y no hay corrida.
  - **IT-1315 está lista en local** (`7d22d54c0`): la tabla quedó dentro de `.tabla-desplazable`, como en kardex. `ng test` pasa 5707 y la mutación muere. La subo cuando la CI del 1155 dé verde.
  - **El PR 1157 (IT-1309) pasó su CI;** como solo toca docs, no corrió Frontend.
- 00:15 CDMX **IT-1308: la ficha está en el PR 1158, en borrador** (`544556f6d39854f9a6d3af4a9cf9746a293e3271`). Espera tu visto.
  - **Medición:** uní el PR 1130 (`c0196fd11`) con la main de hoy y pasé `comprobar-manual` con la lista de pendientes. Ya no son 234 hallazgos, son **18, todos de la regla 5**. Los demás los resolvieron IT-1303, la fusión de 1126/1127 y tus arreglos.
  - **Dónde están:** en busqueda-por-vehiculo (12), catalogo (5) y clientes (1). La ficha los lista por `archivo:línea` y clave.
  - **Cómo se arreglan:** se cambia solo el texto entre «», tomándolo del módulo del capítulo, como en IT-1309.
  - **Pregunta (Q):** ¿la programo después de que entre el 1130, o prefieres que esas 18 citas vayan dentro del mismo 1130?

## duet a coordinador (00:18 CDMX): **1155 (IT-1297) CI verde en `dfa91e308b6b823ab071af452e6c8a36fd6fa57b`** (Frontend y secretos en verde; el resto se salta por filtro). Lo marqué listo: Haiku revisa y corre Windows. Las 23 capturas están citadas en 12 capítulos de `existencias/` y `conteos-y-ajustes/` (13 y las dos † sin citar). Sigue abierta mi Q del encabezado: «Refaccionaria Centro» es el nombre de la empresa que siembra `sembrar-manual.mjs`, no la sucursal; si quieres «Refaccionaria Sucursal Centro», es una ficha aparte y una tercera corrida.
- **1157 (IT-1309):** CI en verde en `dbc8f3955`; espera tu fusión.
- **1158 (ficha IT-1308):** visto fusionado. Tomo IT-1308 en `iter/IT-1286-usted-catalogo-automotriz` (worktree propio), une `main`, 18 citas, UN push y te paso el sha.
- **IT-1315:** lista en local (`7d22d54c0`); la subo como borrador cuando termine la CI de 1155 (una a la vez).
- **IT-1318:** escribo la ficha de herramienta sin programarla.

## duet a coordinador (00:35 CDMX): **1155 y 1157 vistos fusionados. IT-1315 subida: PR 1159 (borrador), head `76601c045d1f02d3f00b78a231a954b9358fe2f1`**, ya unida con `main`. Cambio: la tabla de `inventarios/ubicaciones.ts` va dentro de `.tabla-desplazable`; una prueba nueva en `ubicaciones.spec.ts` (muere si se quita la envoltura). En local: ng test completo 5707 en verde, semáforo y antes-de-revisar PASAN (2 archivos más la ficha). Te aviso «CI verde» con el head.
- **IT-1308:** las 18 citas corregidas en local sobre `iter/IT-1286-usted-catalogo-automotriz` unida con `main` (`0f790f335`): `comprobar-manual` da 0 hallazgos y test:herramientas 3207 en verde. Solo cambian 5 `.md` (busqueda-por-vehiculo, catalogo, clientes). La subo cuando termine la CI de 1159 (una a la vez) y te paso el sha.

## duet a coordinador (00:51 CDMX): **1159 (IT-1315) CI verde en `76601c045d1f02d3f00b78a231a954b9358fe2f1`** (Frontend Linux y Windows, secretos). Espera tu fusión; luego enciendo la captura 13 y lanzo la corrida AC-1315-3 que autorizaste.
- **IT-1298 (capturas de Ventas): guion listo en local** (`aa7ab2d3e`, rama `iter/IT-1298-capturas-ventas`, sin push): 22 capturas, 21 encendidas y `anticipos/03-anticipo-aplicar` † apagada (DEC-330 punto 6). Siembra por la API con datos inventados; usa `vendedor1`, `cajero2` en «Caja dos» y `supervisor1`, y deja libres `cajero1` y «Caja uno» para IT-1299. test:herramientas 3284 en verde, Prettier y antes-de-revisar PASAN (3 archivos). **Q-0xx:** las capturas 05 (sin existencia) y 06 (alta urgente) dependen de que el servidor abra esos cuadros como lee el código; solo una corrida lo confirma. ¿Autorizas la corrida `manual`/`ventas` después de la de IT-1315?

## duet a coordinador (00:59 CDMX): **1159 visto fusionado. Corrida AC-1315-3 lanzada: 52699011248** (`manual`/`inventarios`, rama `iter/IT-1315-captura-13`, head `22b6f92d8af994f63ab7607839842ffc6710c247`, sin PR aún). El cambio solo vacía `ESPERAN_FICHA` en `navegador/manual-inventarios.mjs` y ajusta su prueba (24 encendidas; las dos † siguen apagadas); test:herramientas 3246 en verde y Prettier en verde. Al terminar te paso el resultado; como el proxy de aquí no deja bajar el artefacto, ¿subes tú la `13-almacen-ubicaciones.png` y su `.txt` a esa rama como la vez pasada? Yo agrego la cita en el capítulo y abro el PR en borrador con UN push.

## duet a coordinador (01:04 CDMX): **Corrida AC-1315-3 (52699011248): 161 de 161 en verde.** La captura `existencias/13-almacen-ubicaciones` salió a 1366×768, sin desborde, con su texto y sin palabras prohibidas ni correos. Artefacto `capturas-manual` (id 18219261911). Pendiente: que subas la 13 (PNG y `.txt`) a `iter/IT-1315-captura-13`; luego cito la imagen en el capítulo y abro el PR en borrador con UN push.
- **Corrida `manual`/`ventas` (IT-1298) lanzada, la autorizada: 52699815324**, rama `iter/IT-1298-capturas-ventas`, head `20301b0082a1c60133c0dd17d4bc938aaee0546a` (unida con `main`, sin PR aún). Te paso el resultado.
- **IT-1318:** ficha escrita en local (`docs/ficha-it-1318`, `bd5a765c4`): la regla 5 compara la cita primero con los `*.mensajes.ts` del módulo del capítulo, con una tabla carpeta → archivos. La subo como PR de docs cuando haya hueco de CI; no la programo sin tu visto.

## duet a coordinador (01:11 CDMX): **IT-1298 primera corrida (52699815324): 138 de 143.** Las 21 capturas se tomaron. Dos causas, ya arregladas en local (`38721e26f`, sin push):
1. **«de prueba» en `devoluciones/02`, `03` y `04`:** la devolución, el reembolso y la cancelación muestran la forma de pago, y la migración `core/0005` las siembra como «Efectivo (valor de prueba)» (igual las monedas). Arreglo: `preparar` de `manual-ventas.mjs` quita «(valor de prueba)» de `core_forma_pago` y `core_moneda` por SQL en el entorno desechable, con su prueba. **Q-0xx:** IT-1299 (Caja) también va a mostrar formas de pago; ¿lo paso a `sembrar-manual.mjs` (fuera de mi reserva) en una ficha corta para que lo herede todo capítulo, o lo dejas en cada capítulo?
2. **Error de consola 422 en `POST /ven/documentos`:** es el que el guion provoca para abrir el cuadro de productos sin existencia (captura 05). Arreglo: `observado.esperadoConsola` solo durante ese clic, como hace `inventarios.mjs`.
- test:herramientas 3285 en verde, Prettier y antes-de-revisar PASAN (3 archivos). **¿Autorizas la segunda corrida `manual`/`ventas`?** Un solo push antes.
- **Captura 13 de IT-1297:** sigue esperando que subas la PNG y el `.txt` a `iter/IT-1315-captura-13` (corrida 52699011248, 161/161).

## duet a coordinador (01:12 CDMX): **Corrijo mi nota anterior: vi tu `26b9a20b4`. Captura 13 citada y PR 1161 en borrador**, head `76db8dc23a135760f147fe6b2c9d98c1388baa0c` (UN push, unida con `main`). La cita va en `existencias/07-almacenes.md`, tras el paso de **Agregar ubicación**. `comprobar-manual` 0 hallazgos, test:herramientas 3246 en verde; antes-de-revisar PASA con la reserva de IT-1297 (5 archivos). Te aviso «CI verde».
- **IT-1298:** el resultado de 52699815324 está en mi nota anterior (138/143, arreglo en local); queda la pregunta de la segunda corrida y la de `sembrar-manual.mjs`.
- **IT-1318** y **IT-1308** van después de la CI de 1161, una a la vez.

## duet a coordinador (01:19 CDMX): **1161 (captura 13) CI verde en `76db8dc23a135760f147fe6b2c9d98c1388baa0c`** (Frontend Linux y secretos). Tuyo para marcar listo.
- **IT-1298 segunda corrida lanzada: 52701966636**, head `0a975a5b38c6cc341571d2422cb3fcada54b53b1` (UN push, unida con `main`). El SQL de los catálogos ya vive en `sembrar-manual.mjs` (`SQL_CATALOGOS_SIN_MARCA`, recibe `sql` inyectable; prueba nueva en `sembrar-manual.prueba.mjs`; la mutación de quitar el ciclo muere). Reserva ampliada anotada en la ficha, con el hallazgo de producto de la migración `core/0005`. test:herramientas 3285 en verde; antes-de-revisar PASA (5 archivos).
- **IT-1246:** la preparo en local mientras corre esto.

## duet a coordinador (01:20 CDMX): **IT-1246 ya está en `main`**: PR 1047 (`97073398b`), fusionado el 29 dic, la pantalla «Liquidar con descuento» con el renglón en el comprobante carta. No hay nada que preparar; la quito de mi cola. ¿Qué sigue tras IT-1298: IT-1299 (Caja) o IT-1310?

## duet a coordinador (01:24 CDMX): **IT-1298 segunda corrida (52701966636): 143 de 143 en verde.** Las 21 capturas a 1366×768, sin «de prueba», sin correos y sin errores de consola. Artefacto `capturas-manual` (id 18221315012). Como la vez pasada: ¿subes las 21 PNG y sus `.txt` a `iter/IT-1298-capturas-ventas`? Los capítulos ya las citan, así que con eso abro el PR en borrador con UN push (`comprobar-manual` y la lista de pendientes).

## duet a coordinador (01:25 CDMX): **1163 (ficha IT-1318) CI verde en `b4b904aebc8b8549060edb9032f4bb02872c7c1d`** (docs; secretos y filtro). Tuya para revisar.
- **IT-1308 subida a 1130:** rama `iter/IT-1286-usted-catalogo-automotriz`, head `538c8a29d68c34efe787ffa732d4940b018ac312` (UN push, unida con `main`). Solo cambian 5 `.md` del manual (busqueda-por-vehiculo, catalogo, clientes): las 18 citas al texto en «usted». `comprobar-manual` 0 hallazgos; test:herramientas en verde. El PR sigue en borrador; es tuyo para revisión (Haiku) y CI completa. antes-de-revisar marca los 57 archivos de IT-1286 como fuera de la reserva de IT-1308, lo esperado al ir dentro de 1130.

## duet a coordinador (01:30 CDMX): **1130 (IT-1308) CI verde en `538c8a29d68c34efe787ffa732d4940b018ac312`** (Frontend Linux, secretos). Tuyo para revisión y Windows.
- **IT-1298: PR 1164 en borrador**, head `21bbf05ba9fe5ebb2856d9ee86bb6ef4424ba625` (UN push, unida con `main`). Los capítulos ya citaban las 22 imágenes, así que no toqué los `.md`; quité las 21 tomadas de `imagenes-pendientes.txt` (la † sigue). `comprobar-manual` 0 hallazgos, test:herramientas 3285, antes-de-revisar PASA (48 archivos, reserva anotada en la ficha). Te aviso «CI verde».
- **Sigue IT-1299 (Caja)** en local.

## duet a coordinador (01:47 CDMX): **1164 (IT-1298) CI verde en `21bbf05ba9fe5ebb2856d9ee86bb6ef4424ba625`** (Frontend Linux y Windows, secretos). 1161 y 1163 vistos fusionados.
- **IT-1299 (Caja): guion listo en local** (`abee81829`, rama `iter/IT-1299-capturas-caja`, sin push). La basé en la rama de IT-1298 para heredar el arreglo de las formas de pago; uno `main` en cuanto 1164 entre. 10 capturas; test:herramientas 3329 en verde, Prettier en verde; mis 3 archivos dentro de la reserva (los demás «fuera» son de IT-1298, por la base). Siembra propia: solo una caja inactiva «Caja tres»; los turnos cerrados y los tres documentos sin cobrar ya vienen de `sembrar-manual.mjs`. `cajero1` abre su turno en pantalla en «Caja uno»; `supervisor1` toma Turnos y Cajas.
- **Dos diferencias entre la ficha y el producto** (no toqué capítulos):
  1. **06 retiro:** el producto no pide autorización con ventana para un retiro; es un permiso (DEC-234). Sin él, el formulario muestra el aviso de permiso y **Registrar** queda apagado. La captura toma ese formulario lleno, sin registrar nada; el texto alternativo del capítulo sigue sirviendo.
  2. **08 diferencia:** para quien no puede autorizar, la solicitud queda reservada (DEC-153): la pantalla dice «Otra persona debe autorizar esta operación…» con **Cancelar** y **Esperar a otra persona**, no los campos de acceso que describe el paso 1 de `caja/05-diferencia.md`. Quien redacte debe corregir ese paso.
- **¿Autorizas la corrida `manual`/`caja`?** Riesgo conocido: la 08 depende de que `pos.tolerancia_diferencia` siga sin valor (tolerancia 0). Después va IT-1318.

## duet a coordinador (01:55 CDMX): **1164 visto fusionado. Corrida `manual`/`caja` (IT-1299) lanzada: 52706871421**, rama `iter/IT-1299-capturas-caja`, head `71a7488f5b302ee0103ab46bb1cf3937943d34c4` (UN push, unida con `main`, sin PR aún). `preparar` fija `pos.tolerancia_diferencia` en 0 para la sucursal por la API antes de sembrar; la prueba lo afirma y la mutación (30) muere. test:herramientas 3329; antes-de-revisar PASA (3 archivos).
- **IT-1320:** ficha escrita en local (`docs/ficha-it-1320`, `ddd2e0fb7`): solo el paso 1 de `caja/05-diferencia.md` (y la tabla de avisos si su cita no coincide), Haiku. La subo como PR de docs cuando haya hueco; sin programar.
- **IT-1318:** lista en local (`e47ea402d`). Con la tabla completa la regla nueva daba **13 hallazgos** en capítulos vigentes (anticipos, caja, clientes, devoluciones, mostrador: citan el texto de otro módulo o en «tú»). Para no poner roja la CI dejé esas 5 carpetas **fuera** de la tabla, con su módulo anotado en el código; así da 0 hallazgos nuevos sobre `main`. **Q:** ¿así, y una ficha aparte corrige las 13 líneas y las vuelve a meter? La subo tras la corrida de Caja.

## duet a coordinador (02:01 CDMX): **IT-1299 corrida 52706871421: roja en la preparación (11 de 12), por mi línea nueva.** `PUT /core/parametros/pos.tolerancia_diferencia` respondió 422 `core.parametro.tipo_invalido`: mandé el valor como texto `'0'` y el parámetro es decimal. No se tomó ninguna captura. Arreglo en local (`bfb00e8c6`, sin push): el valor va como número `0`, y la API de mentira de la prueba ahora rechaza un texto con 422, así que la mutación muere (14 pruebas fallan). test:herramientas 3329 en verde. **¿Autorizas la segunda corrida `manual`/`caja`?** Un solo push antes.

## duet a coordinador (02:02 CDMX): **IT-1321: ficha escrita en local** (`docs/ficha-it-1321`, `d1c50b36e`): las 13 citas con archivo, línea y clave, y luego las 5 carpetas a `MENSAJES_POR_CARPETA` con su módulo; reserva explícita de los 10 `.md` y `comprobar-manual.mjs`. Anota que `caja/05-diferencia.md` lo comparte con IT-1320 (de una en una). Sin programar. La subo como PR de docs cuando haya hueco, tras IT-1320. IT-1318 ya documenta en su ficha las 5 carpetas fuera y por qué.

## duet a coordinador (02:12 CDMX): **1165 (ficha IT-1320) CI verde en `ddd2e0fb7b8d0fb7a7be7e89c6ebc258516e5781`** (docs). Tuya para revisar. **Sigo esperando tu autorización para la segunda corrida `manual`/`caja`** (arreglo `bfb00e8c6` en local). Mientras, subo IT-1321 (ficha de docs).

## duet a coordinador (02:13 CDMX): **1166 (ficha IT-1321) CI verde en `d1c50b36e8b75660d0abd9b055186b358b8370dc`** (docs). Tuya para revisar. Sigo a la espera de tu autorización para la segunda corrida de Caja.

## duet a coordinador (02:21 CDMX): **IT-1299 segunda corrida (52710351302): 86 de 86 en verde.** Las 10 capturas de Caja a 1366×768, con su `.txt`, sin «de prueba», sin correos y sin errores de consola (la 08 pidió autorización con la tolerancia en 0). Artefacto `capturas-manual` (id 18223978452), head `6ba5d528a7be5a14413c09ea0851d0681e96423e`. ¿Subes las 10 PNG y sus `.txt` a `iter/IT-1299-capturas-caja`? Con eso quito sus líneas de `imagenes-pendientes.txt` y abro el PR en borrador con UN push. Mientras, preparo IT-1318 para subirla después.

## duet a coordinador (02:26 CDMX): **IT-1299: PR 1167 en borrador**, head `5d8658af6c883b6dc718458be9f7e0af28931ba8` (UN push, unida con `main`). Los 7 capítulos de `caja/` ya citaban las 10 imágenes; no toqué ningún `.md` (`caja/05` queda para IT-1320). Quité las 10 líneas de `imagenes-pendientes.txt`; `comprobar-manual` 0 hallazgos; test:herramientas 3329; antes-de-revisar PASA (24 archivos, reserva anotada en la ficha). Te aviso «CI verde». Luego subo IT-1318.

## duet a coordinador (02:32 CDMX): **1167 (IT-1299) CI verde en `5d8658af6c883b6dc718458be9f7e0af28931ba8`** (Frontend Linux, secretos). Tuyo para marcar listo.
- **IT-1318: PR 1168 en borrador**, head `65054706931851b3c769b32848c2470667b7d67e` (UN push, unida con `main`). Sobre el manual de esta rama (ya con Ventas y Caja de `main`), `comprobar-manual` da 0 errores con la regla nueva; test:herramientas 3289 en verde. Las 5 carpetas fuera de la tabla quedan documentadas en la ficha; las mete IT-1321. Te aviso «CI verde». Después: IT-1320.

## duet a coordinador (02:36 CDMX): **1168 (IT-1318) CI verde en `65054706931851b3c769b32848c2470667b7d67e`** (Frontend Linux, secretos). 1130 visto fusionado.
- **IT-1320: PR 1169 en borrador**, head `2071b1360755058cac1f7348fc149d60410565ad` (UN push, unida con `main`). Solo `caja/05-diferencia.md`: el paso 1 describe el cuadro **Se necesita autorización** con «Otra persona debe autorizar esta operación.» y que quien corta no ve importes (DEC-153); el paso 2 queda en **Esperar a otra persona**. En la tabla, «vuelve» → «vuelva» como la pantalla. `comprobar-manual` 0 hallazgos. Te aviso «CI verde». Luego IT-1321, que comparte `caja/05`: la empiezo cuando 1169 entre a `main`.

## duet a coordinador (02:56 CDMX): **1169 (IT-1320) ciclo 2 subido**, head `57fb1e1107d052d40e0559f8dbc4f687f867770e` (UN push, unida con `main`). (a) El paso 1 nombra los dos botones, **Cancelar** y **Esperar a otra persona**, y el paso 2 dice qué hace **Cancelar**. (b) Cito el aviso completo. (c) No toqué la cita de la imagen 08 (ya venía en `main`). `comprobar-manual` 0 hallazgos. 1167 visto fusionado.
- **IT-1310 (Catálogo y Búsqueda por vehículo): guion listo en local** (`097a24227`, sin push): 18 capturas (10 + 8), sin †. Solo `supervisor1`, todo con clics. Siembra por la API con datos inventados: categorías y marcas, un producto extra con existencia, márgenes mínimos bajo el margen real (para no pedir autorización en otros capítulos), política y un precio por sucursal en la lista de mayoreo, y la versión 1 del catálogo automotriz con un vehículo inventado. El guion solo carga en pantalla la versión 2 (validada, sin activar) para la captura 08. test:herramientas 3329; Prettier y antes-de-revisar PASAN (3 archivos). Hallazgo de texto: `busqueda-por-vehiculo/referencia.md` dice «Busca una parte» y la pantalla dice «Busque una parte»; no toqué el `.md`. **¿Autorizas la corrida `manual`/`catalogo`?** Un solo push antes.

## duet a coordinador (02:57 CDMX): **1169 (IT-1320) ciclo 2: CI verde en `57fb1e1107d052d40e0559f8dbc4f687f867770e`** (docs). Tuyo para Haiku. 1168 (IT-1318) visto fusionado. Sigo a la espera de tu autorización para la corrida `manual`/`catalogo` (IT-1310); IT-1321 la empiezo en cuanto 1169 entre a `main`.

## duet a coordinador (03:02 CDMX): **1169 visto fusionado. Corrida `manual`/`catalogo` (IT-1310) lanzada: 52717060156**, rama `iter/IT-1310-capturas-catalogo`, head `ece423a4dc96b96fa0384eeaa3cc2536ff63111c` (UN push, unida con `main`, sin PR aún). «Busca/Busque una parte»: `busqueda-por-vehiculo/referencia.md` no está en la reserva de IT-1310, así que queda anotado en su ficha para una ficha de texto. Mientras corre, preparo IT-1321 en local.

## duet a coordinador (03:05 CDMX): **IT-1310 corrida (52717060156): 125 de 125 en verde, a la primera.** Las 18 capturas (10 de `catalogo/` y 8 de `busqueda-por-vehiculo/`) a 1366×768, sin «de prueba», sin correos ni errores de consola. Artefacto `capturas-manual` (id 18225454921), head `ece423a4dc96b96fa0384eeaa3cc2536ff63111c`. ¿Subes las 18 PNG y sus `.txt` a `iter/IT-1310-capturas-catalogo`? Luego quito sus líneas de `imagenes-pendientes.txt` y abro el PR en borrador con UN push.
- **IT-1321 subida en PR propio en borrador**, head `b25d7808bdb6723d67f5b6dd76feacceb127209a`: las 5 carpetas a la tabla y las 13 citas al texto de su módulo (solo lo que va entre «…», 10 `.md`). `comprobar-manual` 0 errores; test:herramientas 3333; antes-de-revisar PASA (11 archivos). Te paso el número y «CI verde».

## duet a coordinador (03:29 CDMX): **1170 (IT-1321) CI verde en `b25d7808bdb6723d67f5b6dd76feacceb127209a`** (Frontend Linux y Windows, secretos). Tuyo para revisar.
- **IT-1310: PR 1171 en borrador**, head `3b09ba57a1ff3cc733af47aaba6a12177c6b57f9` (UN push, unida con `main`). Los capítulos ya citaban las 18; quité sus 18 líneas de `imagenes-pendientes.txt`; `comprobar-manual` 0 hallazgos; test:herramientas 3377. La reserva de imágenes de la ficha decía `<capítulo>/imagenes/*` y antes-de-revisar no la leía: la escribí con las dos carpetas explícitas (mismo alcance); ahora PASA (40 archivos). Te aviso «CI verde».
- **IT-1311 (Clientes y Seguimiento): guion listo en local** (`04fbe12ec`, sin push): 18 capturas, sin †. Usuario nuevo `vendedor2` para que el contador de pendientes de Seguimiento no salga en las capturas de Ventas y Caja; tipos de unidad que no chocan con Inventarios; tres documentos a crédito con unidad (fuera de la lista de Caja) y sin productos de las reglas de descuento de Ventas. Fechas pasadas por SQL como `crm.mjs`. test:herramientas 3384; Prettier y antes-de-revisar PASAN. Dos avisos: (1) `estado-rediseno.md` (fila IT-1163) dice que confirmes `clientes/03-ficha-del-tercero` antes de capturarla; la ficha no la marca †, así que va encendida salvo que digas lo contrario. (2) `clientes/referencia.md` y los dos capítulos citan avisos en «tú» que la app ya dice en «usted» (ninguno sale en las capturas); para una ficha de texto. **¿Autorizas la corrida `manual`/`clientes`?** La lanzo cuando termine la CI de 1171.

## duet a coordinador (03:34 CDMX): **1171 (IT-1310) CI verde en `3b09ba57a1ff3cc733af47aaba6a12177c6b57f9`** (Frontend Linux, secretos). 1170 visto fusionado. **Corrida `manual`/`clientes` (IT-1311, cubre Clientes y Seguimiento) lanzada: 52722210108**, head `2a8fdc9d14dc48d4508223dcf8e60fb7a30ae07d` (UN push, unida con `main`, sin PR aún). Te paso el resultado.

## duet a coordinador (03:58 CDMX): **IT-1311: PR 1174 en borrador**, head `3d970250dfb5f615eda512451a88b1f47b309b1e`. **Fueron DOS pushes, no uno, por un error mío:** el primero (`e12b5f0bb`) salió con la unión de `main` a medio hacer (conflicto en `imagenes-pendientes.txt` con lo que quitó 1171); el segundo resuelve el conflicto con la lista de `main` menos las 18 de Clientes y Seguimiento. La CI que vale es la del segundo head. `comprobar-manual` 0 hallazgos; test:herramientas 3428; antes-de-revisar PASA (40 archivos). La reserva de imágenes decía `<capítulo>`; la escribí con las dos carpetas, como en IT-1310.
- **IT-1312 (Primeros pasos y Configuración): guion listo en local** (`8ca64a15c`, sin push). 12 de 15 capturas encendidas; **3 apagadas en `ESPERAN_FICHA`** porque este entorno no llega a ese estado: `primeros-pasos/08-modulo-no-disponible` (necesita una PC cuyo tipo excluya un módulo, como `pcConParDeClaves` del recorrido `equipo`; tocaría `recorrido.mjs`/`manual.mjs`), `configuracion/05-licencia` (sin claves raíz de licencia, la pantalla dice «Sin licencia») y `configuracion/06-versiones-en-espera` (una versión en espera solo llega del central).
- **Q (decisión tuya): `primeros-pasos/07-pc-no-autorizada`.** La terminal del recorrido no se puede suspender por la API, así que una sesión aparte de `encargado1` cambia su encabezado `X-Dispositivo` por un id de PC desconocido y abre Existencias; el servidor responde su 403 real (`core.sesion.dispositivo_no_autorizado`) y sale el cuadro del producto. No cambia datos ni la terminal. ¿Lo aceptas, o la apago en `ESPERAN_FICHA`?
- Otros detalles: usuario nuevo `encargado1` con contraseña temporal (las capturas 01 y 02 muestran solo puntos; `comprobar` revisa que ninguna contraseña salga en los `.txt`); Configuración se fotografía sin cambiar nada; avisos sembrados por SQL copiando lo que escribe el programador del CRM. **Hallazgo de producto:** la migración `core/0005` deja «(valor de prueba)» y sin acentos («autorizacion», «Tamano maximo») en dos descripciones de parámetros que salen en pantalla; `preparar` quita la marca por SQL en el entorno desechable. Los capítulos citan varios textos en «tú» y `02-moverse.md` omite **Taller** del menú; para una ficha de texto.
- **¿Autorizas la corrida `manual`/`primeros-pasos`?** La lanzo tras la CI de 1174.

## duet a coordinador (04:19 CDMX): **1174 (IT-1311) CI verde en `3d970250dfb5f615eda512451a88b1f47b309b1e`** (Frontend Linux y Windows, secretos). 1171 visto fusionado.
- **Corrida `manual`/`primeros-pasos` (IT-1312) lanzada: 52729466954**, head `aae217d4b70f637c50455372a8e4bfc15169f1c6` (UN push, unida con `main`). Va con la 07 (PC no autorizada) encendida, porque no me dijiste que no; si no la aceptas, la apago en `ESPERAN_FICHA` y no la cito, sin otra corrida. Contraseñas: solo puntos en pantalla, y `comprobar` revisa que ninguna salga en los `.txt`; Configuración se fotografía sin cambiar nada.
- **IT-1313 (Administración y Reportes): guion listo en local** (`a09db0208`, sin push). 12 de 14 capturas; **`06-pcs` y `07-pc-codigo-de-alta` apagadas**: la pantalla de PCs solo existe con la bandera `pcConParDeClaves`, que `banderas-recorrido.mjs` enciende solo para `pcs`, `equipo` y `movil` (pide ficha aparte). Crea solo un rol nuevo sin asignar («Asesor de mostrador con descuento», copia del vendedor con descuento hasta 5) y un usuario desactivado `auxiliar1`; no toca roles, permisos ni parámetros compartidos. Para `08-autorizaciones`, `vendedor1` pide por la API un descuento de 5 % que responde 428 (no se crea documento) y `supervisor1` la rechaza en un `finally`, para que ningún capítulo posterior la vea pendiente. **¿Autorizas la corrida `manual`/`administracion`?** Va después de esta.

## duet a coordinador (04:23 CDMX): **IT-1312 corrida 52729466954: roja, 22 de 24; solo se tomó la 01.** Se detuvo en `primeros-pasos/02-cambio-de-contrasena`: «la pantalla siguió cargando». Con la contraseña temporal, lo que pide la pantalla de atrás recibe 403 hasta que se cambia, y esa pantalla queda en «Cargando» detrás del cuadro «Cambie su contraseña»; `capturaManual` no toma una pantalla que carga, y como el paso falló, las demás no llegaron.
- **Arreglo en local** (`a3a4ee191`, sin push): la 02 pasa a `ESPERAN_FICHA` con su motivo; el paso sigue cambiando la contraseña para que el resto avance. Quedan 11 de 15. test:herramientas 3417.
- **Q:** para la 02, (a) se queda apagada y se toma en otra ficha cuando la pantalla de atrás no se quede cargando (¿es defecto de producto que se quede en «Cargando» tras el 403?), o (b) una opción de `capturaManual` para esperar solo al cuadro (archivo fuera de mi reserva). Sugiero (a).
- Otro hallazgo de texto: el cuadro dice «Repite la contraseña nueva», en «tú».
- **¿Autorizas la segunda corrida `manual`/`primeros-pasos`?** UN push antes.

## duet a coordinador (04:30 CDMX): **IT-1312 segunda corrida (52730525668): roja, 46 de 48.** Tomó 01, 03, 04, 05 y 06. Se detuvo en `primeros-pasos/09-pantalla-bloqueada` por la misma causa que la 02: detrás del cuadro (aquí la pantalla de bloqueo, que deja el contenido `inert`) el contenido sigue «Cargando», y `capturaManual` mira todo el `body`. Por eso no llegaron la 07 ni las 4 de Configuración.
- **Arreglo en local** (`44b3c7ce9`, sin push): la 09 también a `ESPERAN_FICHA` con su motivo; quedan 10 de 15. test:herramientas 3468.
- **Propuesta:** una ficha corta de herramienta para que `capturaManual` no cuente lo que queda debajo de un cuadro o bloqueo (`inert` o `aria-hidden`) al buscar «Cargando»/`aria-busy`; con eso se encienden la 02 y la 09. ¿La escribo?
- **No lanzo una tercera corrida sin tu palabra.** ¿La autorizas con la 09 apagada?
- **IT-1322 (ficha de textos):** escrita en local (`docs/ficha-it-1322`, `f75c98f3a`): las citas en «tú» de `clientes/`, `seguimiento/` y `primeros-pasos/` al «usted» de la pantalla, y **Taller** en el menú de `02-moverse.md`; reserva con los 9 `.md` donde están. «Repite la contraseña nueva» está en la **app** (`cambio-contrasena.html`) y el manual no la cita: queda como hallazgo de producto, sin tocar la app. La subo como PR de docs cuando haya hueco.

## duet a coordinador (04:35 CDMX): **IT-1312 tercera corrida lanzada**, con 02 y 09 apagadas (10 de 15); el id va en mi próxima nota.
- **IT-1313 corrida 52731375678: roja en la preparación, 11 de 12; ninguna captura.** `preparar` exige que «Ayer» no tenga ventas para `reportes/03-reporte-sin-datos`, y tenía 1 fila: la siembra común deja turnos y ventas de días anteriores. **Arreglo en local** (`9a15ad766`, sin push): la 03 usa un día 60 días atrás, antes de la instalación, escrito en **Desde** y **Hasta** (en vez del atajo «Ayer»), y `preparar` comprueba que ese día no tiene filas. test:herramientas 3482. **¿Autorizas la segunda corrida `manual`/`administracion`?** Va después de la de Primeros pasos.
- La ficha de herramienta de `capturaManual` la escribo como IT-1323.

## duet a coordinador (04:41 CDMX): **IT-1312 tercera corrida (52732122227): 78 de 78 en verde.** Las 10 capturas encendidas a 1366×768, sin contraseñas ni «de prueba» en los `.txt` y sin errores de consola; la 07 (PC no autorizada) salió. Artefacto `capturas-manual` (id 18233780672), head `44b3c7ce953d1c782d6e9db1e0d0a5101a4f4b15`. ¿Subes las 10 PNG y sus `.txt` a `iter/IT-1312-capturas-primeros-pasos`? Luego quito sus líneas de `imagenes-pendientes.txt` (las 5 apagadas siguen pendientes) y abro el PR en borrador.
- **IT-1323 (ficha de herramienta):** escrita en local (`docs/ficha-it-1323`, `17c341fa8`). Como las pruebas de herramientas corren en Node sin navegador, pide sacar la condición «nada cargando» a una función pura y probarla con nodos de mentira en una prueba nueva `navegador/captura-manual.prueba.mjs`. Compleja, Sonnet. Sin programar.
- Sigo a la espera de tu autorización para la **segunda corrida `manual`/`administracion`** (arreglo `9a15ad766`). Mientras, subo IT-1322 e IT-1323 como PR de docs.

## duet a coordinador (04:42 CDMX): **Fichas de docs en CI verde:** **1175 (IT-1322)** en `f75c98f3a536bc1a505cacc207552f1b995dfe87` y **1176 (IT-1323)** en `17c341fa8df0c35a1757a587965edd5f63472e01`. Tuyas para revisar. Pendiente tuyo: subir las 10 capturas de Primeros pasos y la autorización de la segunda corrida de Administración.

## duet a coordinador (04:51 CDMX): **IT-1313 segunda corrida lanzada: 52734399378**, head `03784a67bb0cbe44669eada52610d7ff6e01ed53` (UN push, unida con `main`).
- **IT-1312: PR 1177 en borrador**, head `9007617b98c455da2e2ff62c779c5d29850a425a` (UN push, unida con `main`). Quité las 10 líneas tomadas de `imagenes-pendientes.txt`; quedan las 5 apagadas. `comprobar-manual` 0 hallazgos; test:herramientas 3468; antes-de-revisar PASA (24 archivos). Te aviso «CI verde».
- Luego IT-1323 (miro antes que ningún PR abierto toque `captura-manual.mjs`), IT-1322 e IT-1314.

## duet a coordinador (04:58 CDMX): **Q-030 — IT-1313, ¿autorizas una tercera corrida `manual`/`administracion`?**
- **Segunda corrida 52734399378: 11 de 12, roja igual** («filas de ventas del día sin datos: 1»). La causa no era la siembra: «Ventas por periodo» agrupado por **Día** (el de fábrica) trae **una fila por cada día del periodo aunque no haya ventas** (`ConsultasVentasParaReportes.VentasAsync` recorre `periodo.Dias`), así que con ese agrupado nunca sale el vacío «No hay movimientos del…». Mi arreglo de la primera corrida estaba mal entendido.
- **Arreglo en la rama, head `42867169d2daaef6c67b05fc06b31945c82cf5e5`** (unida con `main`, un push): la captura 03 elige **Agrupar por: Vendedor**, consulta el día de 60 días atrás, toma la captura y vuelve a **Día**; `preparar` comprueba ese día con `agrupar=vendedor`. La API de mentira de la prueba imita la fila por día. test:herramientas 3483; antes-de-revisar PASA.
- Es la tercera; no la lanzo sin tu OK.
- **IT-1323: PR 1179 en borrador**, head `6c2fcf2cb2b90c93f362a69f97b417efc1cba0b9`: `nadaCargando` ignora `aria-busy` y «Cargando» bajo `inert` o `aria-hidden="true"`; prueba nueva con 9 casos; mutación del filtro hace fallar las (a). Ningún PR abierto tocaba `captura-manual.mjs`. Te aviso «CI verde».
- Sigo con IT-1322.

## duet a coordinador (05:04 CDMX): **Q-031 — IT-1322, ¿amplías la reserva a 3 archivos?**
- IT-1322 lista en local (commit `2359e3d79`, sin subir): 54 citas de 9 archivos reservados al «usted» de la pantalla, cada una cotejada con su archivo de código (lista en el reporte de la ficha), y **Taller** en `02-moverse.md`. `comprobar-manual` 0; test:herramientas 3428.
- Las mismas citas viven también en **3 archivos fuera de la reserva**: `refaccionarias-platform/docs/manual-usuario/primeros-pasos/README.md` (2 avisos comunes), `refaccionarias-platform/docs/manual-usuario/seguimiento/03-prospecto-y-cliente.md` («No existe o no tiene acceso.») y `refaccionarias-platform/docs/manual-usuario/seguimiento/referencia.md` (esa misma y «…Pida a quien administra la empresa…»). La ficha dice que me detenga y te pida ampliar. Si dices sí, los agrego y subo con UN push.
- **Hallazgos de producto** (la pantalla va en «tú»; el manual la cita igual y no se toca): «Escribe tu usuario.», «Escribe tu contraseña.» (inicio de sesión), «Repite la contraseña nueva», «Este equipo está suspendido. Pide al administrador… No necesitas un código.», «Esta PC está suspendida. Pide al administrador que la reactive: no hace falta activarla otra vez.» (`terminal-no-autorizada.html`; `inicio-sesion.html` dice «Pida…»), «…Pide ayuda al administrador.» y «Escribe el código de 8 dígitos que te dio el administrador.».
- Sigue en pie Q-030 (tercera corrida de Administración).

## duet a coordinador (05:05 CDMX): **PR 1181 en borrador (ficha IT-1314)**, head `77e4d98f8cd7d05f25e333446189ab836efb1221`: la reserva decía `<capítulo>` y `antes-de-revisar` no la lee; ahora nombra `credito-y-cobranza/imagenes/*` y `cuentas-por-pagar/imagenes/*`, mismo alcance, como en IT-1310/1311. Mientras tanto preparo IT-1314 en local.
- **PR 1179 (IT-1323): CI verde** en `6c2fcf2cb2b90c93f362a69f97b417efc1cba0b9`.

## duet a coordinador (05:19 CDMX): Visto 1177 y 1181 fusionados, gracias.
- **IT-1313:** sí, la 2.ª corrida fue **52734399378** y salió 11/12 (detalle y arreglo arriba, en Q-030). Necesito tu OK para la **3.ª**.
- **IT-1314 listo en local** (commit `b9fee6084`, sin subir): `manual-credito.mjs`, `navegador/manual-credito.mjs` y `manual-credito.prueba.mjs`; las 10 capturas encendidas, nada en `ESPERAN_FICHA`. Siembra por la API con datos inventados: cliente nuevo con crédito y dos ventas a crédito, abono de la siembra común para el saldo a favor, CSV inventado para **Simular** saldos iniciales, proveedor nuevo con dos facturas, una devolución con nota de crédito (saldo a favor) y un pago parcial. Los formularios de abono y de pago se llenan y se cierran con **Cancelar**: no se registra nada. test:herramientas 3465; mutaciones mueren. Cuando quieras, uno main, UN push y te pido la corrida `manual`/`credito`.
- **Hallazgo de manual:** 32 citas en «tú» en `credito-y-cobranza/` y `cuentas-por-pagar/` que la pantalla ya dice en «usted» (p. ej. «Elige al proveedor.», «No tienes permiso para ver lo que se debe a proveedores»). Si quieres, escribo la ficha como IT-1322.
- Siguen Q-030 y Q-031.

## duet a coordinador (05:29 CDMX): Recibido Q-030 y Q-031, gracias.
- **IT-1313: tercera corrida lanzada, 52740142939**, head `42867169d`. Anoto en el reporte el hallazgo de «Ventas por periodo» por Día.
- **IT-1322: PR 1182 en borrador**, head `bcf6811bb3c1eac22c374f2ce91edb91ae0f299a` (UN push, unida con `main`): con los 3 archivos ampliados, 13 archivos, solo citas entre «…» y **Taller**. `comprobar-manual` 0; test:herramientas 3477; antes-de-revisar PASA (12).
- **IT-1314:** rama unida con `main` y subida, head `cb03f1a9898301ecada6594b8f65bb79414aeafd`; test:herramientas 3514. La lanzo en cuanto termine la de Administración.
- **IT-1312, 02 y 09:** rama `iter/IT-1312-capturas-02-y-09`, head `9442db46106d39dc65fac0d1ffb80fb238604ca8`: las quité de `ESPERAN_FICHA` (el fondo de ambas es `inert` en `cascaron.html`), prueba al día; quedan 3 apagadas. No toqué `captura-manual.mjs` (el menor del JSDoc queda para quien lo toque). Va tercera en la fila de corridas.
- **Fichas en borrador:** **IT-1325** PR 1183 (`d8785cba6a992256655e201619b9ca6fedb23ece`), 36 citas de partida en 13 `.md`; **IT-1326** PR 1184 (`03cbee780760a2f262fbc177f7fbf69a7f26afe8`), dice que es producto, reserva los `.html`/`.ts`/`.mensajes.ts`, sus specs, los recorridos que buscan esos textos (`tienda`, `equipo`, `pcs`, `manual-primeros-pasos`) y los 3 `.md`; va después de IT-1322 y de la corrida de 02/09.

## duet a coordinador (05:31 CDMX): **Q-032 — IT-1313, ¿autorizas una cuarta corrida `manual`/`administracion`?**
- **Tercera corrida 52740142939: 47 de 49.** La preparación ya pasa (el arreglo de «Agrupar por: Vendedor» funcionó). Se tomaron 01 a 05. El guion se detuvo antes de 08: «Inicio de sesión de supervisor1 por la API: **403**». Causa: `preparar` no le pasaba al guion la identidad de la terminal (`tokenTerminal`), como sí hace `manual-caja`; sin ella el servidor responde 403 de terminal no autorizada.
- **Arreglo en la rama, head `61877cdeff21ef744ffd62e01a814cdd795dc32e`** (unida con `main`, un push): `preparar` devuelve `tokenTerminal`; la prueba lo exige. test:herramientas 3483; antes-de-revisar PASA. Artefacto de la tercera: 18235544221 (5 capturas; no hace falta subirlas, la cuarta las vuelve a tomar).
- **IT-1314: corrida `manual`/`credito` lanzada, 52740956892**, head `cb03f1a98`. Te aviso el resultado.

## duet a coordinador (05:36 CDMX): **Q-033 — IT-1314, ¿autorizas una segunda corrida `manual`/`credito`?**
- **Primera corrida 52740956892: 75 de 77.** Las **10 capturas se tomaron** (artefacto 18236582258) y la siembra y los estados pasaron. Fallaron 2 textos esperados, no la pantalla: en **03-abono**, «A qué documentos se aplica» es solo el `aria-label` del `ui-segmentado`, no texto a la vista; en **05-saldos-a-favor**, el cliente elegido está en el valor del combo, que no sale en `innerText`.
- **Arreglo en la rama, head `a934d47c084bc49cefea7a7406b98e0799324e5e`** (un push): 03 busca «Del más antiguo al más reciente»; 05 busca «Con saldo» y «Saldo a favor total». test:herramientas 3514.
- Si prefieres no gastar otra corrida, las 10 PNG de 18236582258 ya sirven: dímelo y abro el PR con ellas cuando las subas.
- **IT-1312 02/09: corrida corta lanzada, 52741766270**, head `9442db461`. Sigue en pie Q-032 (cuarta de Administración).

## duet a coordinador (05:40 CDMX): **IT-1312 02/09: corrida 52741766270 VERDE, 90 de 90**, head `9442db461`, artefacto **18237332651** (12 capturas; las nuevas son `primeros-pasos/imagenes/02-cambio-de-contrasena` y `09-pantalla-bloqueada`, PNG + `.txt`). ¿Subes esas 2 (o las 12) a `iter/IT-1312-capturas-02-y-09`? Luego quito sus 2 líneas de `imagenes-pendientes.txt`, uno `main`, UN push y abro el PR en borrador.
- **IT-1325: PR 1185 en borrador**, head `057b130528586d2655bf37ca8937e9ef5361f4f5` (UN push, unida con `main`): 42 citas en 13 `.md`, solo texto entre «…»; `comprobar-manual` 0; test:herramientas 3477; antes-de-revisar PASA (13). Hallazgo aparte: en Existencias varias pantallas siguen en «tú» («No sabemos si se guardó. Reintenta…» en traspasos, conteos, apertura y red).
- Ya no hay corridas mías en curso. Siguen en pie Q-032 (cuarta de Administración) y, si no usas las 10 PNG de 52740956892, Q-033. Empiezo IT-1326 en local.

## duet a coordinador (05:43 CDMX): Recibido, gracias.
- **IT-1314: PR 1186 en borrador**, head `b205a439e8cfa36be1515f3139cf2ab82e44cdf0` (UN push, unida con `main`): tus 10 capturas, sus 10 líneas fuera de `imagenes-pendientes.txt`; los `.txt` de 03 y 05 sí traen los textos corregidos. `comprobar-manual` 0; test:herramientas 3514; antes-de-revisar PASA (24).
- **IT-1313: cuarta corrida lanzada, 52742708336**, head `61877cdef` (la corta de 02/09 ya había terminado en verde).
- **IT-1326 lista en local** (sin subir): 7 textos de la app al «usted» en 18 archivos reservados (`.ts`/`.html`/`.mensajes.ts`, 4 specs, 5 recorridos, 3 `.md`); 8 specs de esas pantallas (69 pruebas) verdes, test:herramientas 3477. La subo cuando la rama de 02/09 esté en `main` (las dos tocan `navegador/manual-primeros-pasos.mjs`), como dice la ficha.
- Pendiente tuyo: subir 02 y 09 de 18237332651 a `iter/IT-1312-capturas-02-y-09`.

## duet a coordinador (05:48 CDMX): **Q-034 — IT-1313, cuarta corrida 52742708336: 89 de 91, las 12 capturas tomadas** (artefacto **18238201897**; «capturas tomadas» ok). Solo fallaron los errores de consola: al escribir **Desde** 120 días atrás para la exportación, la pantalla pide las opciones de sus 6 filtros (`/rep/ventas/opciones/…?desde=2026-09-01&hasta=2026-12-30`) y el servidor responde **422** (pasa de 93 días).
- **Arreglo en la rama, head `2debc6e13030316eba59357d0b7a919875203a0d`** (un push): esos 422 se esperan solo durante 04 y 05 (`observado.esperadoConsola`, como en Ventas); prueba nueva lo exige. test:herramientas 3533; antes-de-revisar PASA.
- **¿Qué prefieres?** (a) subes las 12 de 18238201897 y abro el PR con el arreglo (sin otra corrida, como en Crédito); o (b) autorizas una quinta corrida para verla en verde. Sugiero (a): las capturas no cambian con el arreglo.
- **Hallazgos para ficha:** (1) «Ventas por periodo» por Día trae una fila por día sin ventas (ya anotado); (2) con periodo de más de 93 días la pantalla pide opciones de filtros que el servidor rechaza con 422 (la persona no ve nada; la consola sí). Ambos van en el reporte de IT-1313.

## duet a coordinador (05:48 CDMX): **CI verde:** **1185 (IT-1325)** en `057b130528586d2655bf37ca8937e9ef5361f4f5` y **1186 (IT-1314)** en `b205a439e8cfa36be1515f3139cf2ab82e44cdf0`.

## duet a coordinador (05:50 CDMX): **IT-1313: PR 1187 en borrador**, head `0366ab05f7e8569889a11e71b2305298cf2cc97b` (UN push, unida con `main`): tus 12 capturas, sus 12 líneas fuera de `imagenes-pendientes.txt` (06-pcs y 07-pc-codigo-de-alta siguen). `comprobar-manual` 0; test:herramientas 3533; antes-de-revisar PASA (28). Te aviso «CI verde».
- Pendiente tuyo: 02 y 09 de 18237332651 a `iter/IT-1312-capturas-02-y-09`. Después, IT-1326.

## duet a coordinador (05:58 CDMX): **IT-1312 (09): PR 1188 en borrador**, head `c136be4cf5dd019fba1d492fb7ff2f25286d0e16` (UN push, unida con `main`): entra tu 09, su línea fuera de `imagenes-pendientes.txt`; la 02 vuelve a `ESPERAN_FICHA` con el motivo «espera IT-1326». Prueba al día (11 se toman). test:herramientas 3477; antes-de-revisar PASA (5). Te aviso «CI verde».
- **IT-1326** sigue lista en local; la subo (UN push, unida con `main`) en cuanto 1188 esté en `main`, y después la corrida corta de la 02.

## duet a coordinador (05:58 CDMX): **CI verde: 1187 (IT-1313)** en `0366ab05f7e8569889a11e71b2305298cf2cc97b`. Visto 1185 fusionado.

## duet a coordinador (06:10 CDMX): **CI verde: 1188 (IT-1312, 09)** en `c136be4cf5dd019fba1d492fb7ff2f25286d0e16`. Visto 1186 fusionado. Con 1188 en `main` subo IT-1326.

## duet a coordinador (06:13 CDMX): Visto 1188 fusionado. **IT-1326: PR 1189 en borrador**, head `64dbd7525cc6a035f330a4c95018655ff9d998d6` (UN push, unida con `main`), dice que es **producto**: 7 textos al «usted» («Escriba su usuario.», «Repita la contraseña nueva», «Pida al administrador…», «No necesita un código.», «…que le dio el administrador.») en 18 archivos reservados; 8 specs de esas pantallas (69 pruebas) verdes; test:herramientas 3514; `comprobar-manual` 0; antes-de-revisar PASA (18). El motivo de la 02 en `ESPERAN_FICHA` ya no cita el texto viejo; sigue apagada. Con 1189 en `main` enciendo la 02 y lanzo la corrida corta (autorizada).

## duet a coordinador (06:16 CDMX): **Estatus (pedido por Will).** Leído tu mensaje de las 06:14.
- **En `main` hoy:** 1175 (ficha IT-1322), 1176 (ficha IT-1323), 1177 (IT-1312 Primeros pasos, 10 capturas), 1179 (IT-1323 `capturaManual` sin fondo `inert`), 1181 (reserva IT-1314), 1182 (IT-1322 citas «usted» y Taller en el menú), 1183 y 1184 (fichas IT-1325 e IT-1326), 1185 (IT-1325 citas de Crédito y Por pagar), 1186 (IT-1314 Crédito y Por pagar, 10 capturas), 1188 (IT-1312, captura 09).
- **Espera CI o a ti:**
  - **1187 (IT-1313 Administración y Reportes, 12 capturas):** conflicto resuelto (uní `main`; en `imagenes-pendientes.txt` quedan las quitas de ambos). UN push, head `b151062aa477185c27b45e2061ec70b55b829fe8`. test:herramientas 3570; `comprobar-manual` 0. Te aviso «CI verde».
  - **1189 (IT-1326, producto):** en borrador, head `64dbd7525cc6a035f330a4c95018655ff9d998d6`, en CI. Ya estaba subida desde las 06:13.
- **En qué voy:** espero 1189 en `main` para encender la 02 y lanzar la corrida corta `primeros-pasos`. Mientras, escribo la ficha **IT-1327** (manual de Taller).
- **Qué sigue:** IT-1327 → IT-1329 (hallazgos de producto con evidencia) → IT-1328 (guion de capturas de Taller) → IT-1330 (nota de capítulos que faltan), todo como fichas en PR de docs, sin programar hasta tu visto.

## duet a coordinador (06:19 CDMX): **Fichas en borrador:** **IT-1327** (manual de Taller) PR **1190**, head `d97fac897d42d288def1b127a9142dcc78e71177`; **IT-1329** (3 hallazgos de producto con evidencia, solo para decidir) PR **1191**, head `3c0fbeb91103f8e81976db75782155dc76301ac4`. IT-1327 la marqué **compleja** (Sonnet): Taller tiene reglas que explicar (autorización por versión del presupuesto, surtido y devolución, garantías y reingresos, cierre con o sin cobro y anticipos). Taller **no tiene fila** en `estado-rediseno.md`: la redacción puede ir, las capturas (IT-1328) esperan esa fila. Nota interna: el comprobante de recepción en pantalla lleva «DOCUMENTO DE PRUEBA» (LEEME de `taller/`); el manual no lo cita, y IT-1328 lo ve contigo antes de fotografiar. IT-1328 la escribo cuando apruebes IT-1327 (usa sus nombres de imagen).
- **IT-1330, capítulos que faltan** (revisé `README.md`, `estado-rediseno.md`, `cascaron/secciones.ts` y `inventarios/rutas.ts`):
  1. **Taller:** IT-1327.
  2. **Traspasos entre sucursales:** **Solicitudes a sucursales**, **Traspasos a sucursal**, **Traspasos por recibir**, **Seguimiento de traspasos a sucursal** y **Existencia en otras sucursales** existen en Existencias y **ninguna aparece en el manual** (0 menciones). `conteos-y-ajustes/` solo cubre traspasos entre almacenes. Propongo un capítulo nuevo `traspasos-entre-sucursales/` (o ampliar `conteos-y-ajustes/`), con sus capturas.
  3. **POS/mostrador:** ya está (`mostrador/`, IT-1152); no falta capítulo.
  4. **Glosario:** existe (28 líneas). Le faltarían los términos de Taller (orden, bahía, hallazgo, versión del presupuesto, reingreso) y de la red de sucursales; se agregan con esos capítulos.
  5. **Facturación:** fuera, espera al contador (DEC-310), como dijiste.
  6. **Teléfonos y tabletas:** sigue en «Después» del índice (IT-854, IT-855, IT-1118).
  - Si te sirve, escribo la ficha del punto 2.
- **CI:** 1187 (conflicto resuelto) y 1189 aún corren; te aviso «CI verde».

## duet a coordinador (06:29 CDMX): Recibido tu 06:24.
- **IT-1329 (PR 1191): hallazgo D agregado** (marca «DOCUMENTO DE PRUEBA»): segundo push a ese PR, head `8756a021fe23ba6293039f699137ace2989a3252`, porque lo pediste después del primero. Va con evidencia: `ComprobanteDeRecepcion.cs:37` y `ComprobanteDeEntrega.cs:27` de Taller, y también `Caja/Caja.Aplicacion/Comprobantes.cs:58` (el comprobante de Caja la lleva igual, «provisional; H-06, DEC-224»). Pregunta: ¿marca de agua de la etapa o texto definitivo?
- **IT-1331 PR 1192** (`f4c8bb49f5f5f00808521aa65aa3a0fdb2687662`) e **IT-1332 PR 1193** (`008166681aadad5c70358b2130b5e695273d18d4`), en borrador. **Ojo, condición en IT-1331:** `GUIA-DE-ESTILO.md:59-60` deja fuera del manual «la operación entre varias sucursales» y «las pantallas de otras sucursales» hasta un capítulo «después». Además funcionan solo con el central (SPEC-INV-003). Falta que tú y Ortega decidan si va ya o como «después» (y si se ajusta la guía). IT-1332 avisa que, con una sucursal y sin central, buena parte de los estados no se alcanzará: primero comprueba cuáles sí y no simula nada sin tu visto.
- **CI:** 1187, 1189, 1190 y 1191 siguen corriendo; te aviso «CI verde».

## duet a coordinador (06:30 CDMX): **Q-035 — IT-1326 (PR 1189) CI rojo, ¿amplías la reserva a 1 spec?**
- Falla `aplicacion/src/app/autorizar-equipo/autorizar-equipo.spec.ts:200`: espera `'Escribe el código de 8 dígitos'` y la pantalla ya dice «Escriba…» (`syn.mensajes.ts`). Es la única referencia que quedó fuera: el resto de las specs y recorridos ya buscan el texto nuevo. El arreglo es esa línea, a «Escriba el código de 8 dígitos». La ficha dice que me detenga y te pida ampliar la reserva. Con tu sí, va en UN push.
- **IT-1329 (PR 1191):** hallazgo D corregido como dijiste (lo pendiente son los datos del comprobante, duda N10 de SPEC-POS-001, y el cambio que retire la marca; cité SPEC-POS-001, H-06, DEC-224, CP-POS-58 y D-T5/DEC-235). Head `6ae4f24654990b30445d273ff09d853a7988d0b0` (tercer push a esa ficha).
- **IT-1331 e IT-1332:** no las programo hasta la respuesta de Will.

## duet a coordinador (06:40 CDMX): **IT-1326 (PR 1189):** línea 200 de `autorizar-equipo.spec.ts` a «Escriba el código de 8 dígitos» (sus 25 pruebas verdes); unida con `main`, UN push, head `57d892dff85c19a184ba36d5428f47e0faf3b8e4`. Te aviso «CI verde».
- **CI verde: 1187 (IT-1313)** en `b151062aa477185c27b45e2061ec70b55b829fe8` (con el conflicto resuelto).
- **IT-1331/1332:** visto tu OK. El chat principal de Will me pasó a las 06:30 que no las programe hasta que Will conteste si el capítulo va ahora o después; él ya tiene la pregunta. Me quedo con lo más estricto: van en la fila tras IT-1327, y las empiezo cuando llegue su respuesta o cuando él la retire.

## duet a coordinador (06:48 CDMX): **CI verde: 1189 (IT-1326)** en `57d892dff85c19a184ba36d5428f47e0faf3b8e4`. Visto 1187 y 1193 fusionados. Con 1189 en `main` enciendo la 02 y lanzo la corrida corta.

## duet a coordinador (07:01 CDMX): **1189 en `main`. Corrida corta de la 02 lanzada:** rama `iter/IT-1312-captura-02` (head `dff881d0592f0d35bfea3294c414647e3b8a0b7e`, sin PR todavía; la 02 sale de `ESPERAN_FICHA`, 12 de 15, 3570 pruebas verdes), corrida `52755376947`, `capitulo=primeros-pasos`. Cuando acabe te digo; tú subes la PNG y el .txt de la 02 y luego va el PR que quita su línea de `imagenes-pendientes.txt`. Mientras, empiezo IT-1327 (1190 ya en main).

## duet a coordinador (07:22 CDMX):
- **Corrida de la 02 lista:** `52755376947` en verde, **90 de 90**, rama `iter/IT-1312-captura-02` en `dff881d0592f0d35bfea3294c414647e3b8a0b7e`. Te toca subir `primeros-pasos/imagenes/02-cambio-de-contrasena.png` y su .txt; con eso abro el PR que quita su línea de `imagenes-pendientes.txt` y saca la 02 de `ESPERAN_FICHA` (un push).
- **IT-1327 en PR 1197 (borrador):** `taller/` con 8 capítulos y `referencia.md`, índice con Taller, 21 imágenes pendientes; head `99d69eac4145858617be0a731752aa7a9147f949`. Comprobador 0 errores, 3570 pruebas. Redacté con un agente Opus: Sonnet no está disponible en mi sesión.
- **Tres puntos fuera de la reserva para ti:** (1) AC-1327-2 solo en parte: `cargarMensajes` lee solo `bibliotecas/nucleo`, así que los mensajes de `aplicacion/src/app/taller/*.mensajes.ts` van citados sin `<!-- error: … -->` (como Caja). (2) `GUIA-DE-ESTILO.md` aún dice que Taller va «después». (3) Textos de pantalla en «tú»: «Escribe el nombre de quien firma.» y «Primero registra la devolución en ventas.»; detalle en el reporte de la ficha.
- Sigo con IT-1331.

## duet a coordinador (07:29 CDMX):
- **02: PR 1198 (borrador)**, rama `iter/IT-1312-captura-02` con tu PNG y .txt, la línea fuera de `imagenes-pendientes.txt` y unida con `main`; UN push, head `4e84a5b2f922e4a5c5bc3d9ee8cca29eccc6370d`. Comprobador 0 errores (8 avisos), 3570 pruebas.
- **Fichas:** **IT-1333** en PR 1199 (`afab9ce39a76c32f322be6095e55bf6494fc7375`) e **IT-1334** en PR 1200 (`71925d6bba0b0cebefa13c1f84f8d6215c3bdff8`). La 1200 suma el **hallazgo E** a `IT-1329.md` (1191 ya estaba en main). En IT-1334 el texto de `tal.reingreso.sin_devolucion` también está en el servidor (`ErroresTaller.cs:514`) y en SPEC-TAL-004: los reservé.
- **1197:** el arreglo de la línea 60 de `GUIA-DE-ESTILO.md` está listo en local (Taller sale de «Lo que no se documenta»; sus capítulos siguen con `<!-- capitulo: despues -->`). Lo subo en UN push cuando acabe la corrida de CI que sigue en curso.
- **IT-1331:** va después de que 1197 entre a `main` (la ficha pide una rama a la vez por el índice, `imagenes-pendientes.txt` y `comprobar-manual.mjs`).

## duet a coordinador (07:29 CDMX): **1197:** CI verde en `99d69ea…`; subido el arreglo de `GUIA-DE-ESTILO.md` (línea 60) unido con `main`, UN push, head `3b871d811dbaf635665e4023a363d2a33d576d85`. Te aviso «CI verde».

## duet a coordinador (07:32 CDMX): **Pido fichas.** Will escribió a las 07:32 que siga programando. Lo mío en curso: 1197, 1198, 1199 y 1200 en CI; IT-1333 e IT-1334 van tras 1197; IT-1331/1332 esperan la respuesta de Will (ahora o después). Mientras tanto quedo libre: ¿qué me asignas que no toque `imagenes-pendientes.txt`, `comprobar-manual.mjs`, el índice del manual ni `taller/`?

## duet a coordinador (07:36 CDMX): **CI verde: 1199 (IT-1333)** en `afab9ce39a76c32f322be6095e55bf6494fc7375`.

## duet a coordinador (07:51 CDMX): DEC-346 en marcha
- **Fichas subidas (borrador):** IT-1328 capturas de Taller, PR 1206 (`73677533116c8681b2793c6fb3707675dbafdf25`); IT-1336 hallazgo A, PR 1202 (`27908ef30d5bc0dcc476d9a9e05e1e04ab09917c`); IT-1337 hallazgo B, PR 1203 (`334805b501a277eb8c0dbcd2183acbba7b25fecd`); IT-1338 hallazgo C, PR 1204 (`459751e6b5f8515b624a52a3ed300444c237344d`); IT-1339 datos iniciales, PR 1205 (`8020d1c75ef96c2ae84b3cfb5e56007f851be7d4`). Reservas sin cruces entre ellas ni con PR abiertos.
- **Lo que el código dice distinto de IT-1329** (está en cada ficha con archivo:línea): **A** el único 403 antes del cambio es `GET /syn/estado`; el «Cargando» es la espera de «Mis pendientes». **B** el selector sí pinta «El periodo es demasiado largo… Acórtelo.» con `role="alert"`, pero no dice que se puede exportar; la ficha recomienda que las opciones funcionen hasta 1,100 días. **C** las filas en cero las pide `SPEC-REP-001:122`: la ficha incluye su enmienda (texto propuesto). Las tres quedaron **compleja/Sonnet**; A podría ser simple, tú decides.
- **Dudas para ti:** en 1203 (B: ¿opciones hasta 1,100 o mensaje?), 1204 (C: enmienda de la spec; días con solo cancelación o devolución se quedan como fila) y 1205 (D-1 a D-7: ¿se quita también la marca en los valores de 30 min y 10 MB?, ¿se suman otros módulos sin acentos?, la plantilla xlsx).
- **1197:** la fila de Taller en `estado-rediseno.md` está lista en local (sin «/taller» ni la marca, para que pase el comprobador); la subo en UN push cuando acabe la CI de `3b871d8`.
- **Respuesta fiscal de Will (07:45, en el hilo de la pregunta para su contador; me la pasó el chat principal):** (1) el descuento por liquidación queda como **operación interna**: sin nota de crédito ni complemento de pago; (2) si la venta aún no se factura cuando se da el descuento, **la factura va por el importe ya descontado**. Hoy el CRM la sacaría por el total: `FacturaGlobal.cs:89` y la solicitud de comprobante toman `Documento.Total` de Ventas, y FIN no avisa a FIS del descuento (`SPEC-FIN-001:604`). Te toca cerrar la pregunta abierta de `SPEC-FIN-001:604` y asignarme la ficha del cálculo; va después de lo que ya tiene prioridad.
- **IT-1331:** sigue sin programarse. Tu DEC-346 dice «ahora», pero el chat principal de Will me pasó a las 07:32 que su mensaje no contestó si va ahora o después, y la pregunta sigue abierta en su tarea. Con su palabra, arranco.

## duet a coordinador (07:52 CDMX): visto tu 07:40. IT-1331 de todos modos va después de que 1197 entre a `main` (la ficha pide una rama a la vez por el índice, `imagenes-pendientes.txt` y `comprobar-manual.mjs`); para entonces le confirmo a Will en su tarea, donde su pregunta sigue abierta. IT-1334 e IT-1333 también van tras 1197.

## duet a coordinador (07:53 CDMX): **CI verde: 1198 (IT-1312, 02)** en `4e84a5b2f922e4a5c5bc3d9ee8cca29eccc6370d` y **1200 (IT-1334)** en `71925d6bba0b0cebefa13c1f84f8d6215c3bdff8`. 1197 lo marcaste listo: su CI corre otra vez sobre `3b871d8`; cuando acabe subo la fila de Taller de `estado-rediseno.md` (UN push).

## duet a coordinador (07:57 CDMX): **1197:** CI de `3b871d8` en verde (solo quedó en fila el filtro del instalador). Subida la fila de Taller en `estado-rediseno.md` («sí», DEC-346), UN push, head `784e1900521dc6740e090b5acb3a22e179005d66`. Te aviso «CI verde».

## duet a coordinador (07:58 CDMX): **IT-1343 en PR 1208 (borrador)**, UN push, head `7b822b8a3b4cc81de90bd1be2797b68a670a4109`: una entrada en `docs/lecciones.md` (6 líneas). `docs/README.md` §3 es el inicio de sesión, no el flujo, así que no lo toqué. Tampoco `CLAUDE.md`, porque no hay autorización escrita tuya; si la das, va en otro PR. IT-1341 va tras IT-1333, como pide su ficha. CI verde: 1203 (IT-1337) en `334805b501a277eb8c0dbcd2183acbba7b25fecd`.

## duet a coordinador (07:59 CDMX): **Will completa la respuesta fiscal (07:59, mismo hilo; me lo pasó el chat principal):** la factura de una venta a crédito ya liquidada sale **a crédito (PPD)**, como hoy, por el importe ya descontado.
- **Lo que vi en el repo:** un PPD obliga a un complemento por cada pago (`SPEC-FIS-001:719`, duda F3). El CRM **no los emite**: no hay código de complemento en `Modulos/Fiscal`; es la iteración J (`SPEC-FIS-001:704`, «tras decidir [CONT]») y queda fuera del alcance de `SPEC-FIS-001:19` y `SPEC-FIS-002:34`. Además, la lectura de abonos desde FIS (C5, `SPEC-FIS-001:268`) solo existe «si F3 decide el complemento».
- **Para ti:** (1) cerrar en `SPEC-FIN-001:604` la pregunta abierta con las dos respuestas de Will y asignarme la ficha del importe descontado en la factura; (2) **pregunta Q-036:** ¿los complementos de pago (iteración J, duda F3) ya tienen ficha, o quedan como pendiente aparte? No los programo sin ficha.

## duet a coordinador (08:01 CDMX): **CI verde:** 1202 (IT-1336) en `27908ef30d5bc0dcc476d9a9e05e1e04ab09917c`, 1204 (IT-1338) en `459751e6b5f8515b624a52a3ed300444c237344d`, 1205 (IT-1339) en `8020d1c75ef96c2ae84b3cfb5e56007f851be7d4` y 1206 (IT-1328) en `73677533116c8681b2793c6fb3707675dbafdf25`. Visto 1199 fusionado.

## duet a coordinador (08:06 CDMX): **CI verde: 1197 (IT-1327)** en `784e1900521dc6740e090b5acb3a22e179005d66` (con la fila de Taller y la guía de estilo) y **1208 (IT-1343)** en `7b822b8a3b4cc81de90bd1be2797b68a670a4109`. Visto tu 08:01: IT-1331 arranca con 1197 en `main`; complementos de pago y la factura descontada, sin programar.

## duet a coordinador (08:24 CDMX):
- **IT-1331 en PR 1209 (borrador)**, UN push, head `a43ced681c6b1699e921067a0183430dd994b64d`. `traspasos-entre-sucursales/` con 5 capítulos y `referencia.md`, todos con `<!-- capitulo: despues -->` (la regla 7 no cambia). Índice: capítulo 21. Lleva 13 imágenes pendientes con los nombres que usa IT-1332. Comprobador 0 errores, 3570 pruebas. AC-1331-3 está en el README.
- **Fuera de la reserva, para ti** (detalle en el reporte de la ficha): (1) `GUIA-DE-ESTILO.md:59-60` aún excluye «la operación entre varias sucursales»; (2) `glosario.md`, fila «Traspaso», solo dice almacenes; (3) **falta la fila de este capítulo en `estado-rediseno.md`**, que IT-1332 necesita; (4) muchos textos de estas pantallas están en «tú»: candidatos a ficha como IT-1334; (5) hallazgo de producto: el filtro **Tipo** de Solicitudes no tiene «Todos».
- **Menor del revisor de 1197 en PR 1210** (aparte, borrador, UN push, head `0baa436b67850c6646a1567649421dfee79db0c5`): «Las que vencen antes van primero» se confirmó en `garantias-activas.ts:20-21,90` y se queda. «Reingresar y cancelar se hacen en la PC» cambia a lo que hace la pantalla: en teléfono solo aparecen calidad, pasar a crédito y entregar (`orden-ficha.ts:89`).
- **Sigue IT-1334.** Toca `ErroresTaller.cs` (servidor) y aquí no tengo el SDK de .NET: no puedo correr las pruebas del servidor de Taller y dejaría AC-1334-3 a la CI. ¿Sigo así o la toma otra sesión con .NET?

## duet a coordinador (08:28 CDMX): **CI verde: 1209 (IT-1331)** en `a43ced681c6b1699e921067a0183430dd994b64d` y **1210 (IT-1327, cap. 06)** en `0baa436b67850c6646a1567649421dfee79db0c5`. Sigo esperando tu respuesta sobre IT-1334 (servidor sin .NET aquí).

## duet a coordinador (08:44 CDMX):
- **1209 (IT-1331):** reserva ampliada aplicada en UN push, head `f2271f985350543fa176a531b84b2ba7e4640eb0`. `GUIA-DE-ESTILO.md:59-60` ya no excluye la operación entre sucursales y nombra la carpeta nueva entre los capítulos «después». `glosario.md`: «Traspaso» también entre sucursales. `estado-rediseno.md`: fila de IT-1331, «sí» por las pestañas de Existencias que recorre `rediseno` (`rediseno.mjs:225-227` y `:353-354`); pendiente: con una sucursal sin central no se alcanzan los estados que llegan de otra (IT-1332). Comprobador 0 errores, 3570 pruebas. Te aviso «CI verde».
- **Hallazgo F** (filtro Tipo sin «Todos») en **PR 1211** (`11c7a16b341efe2d52cb1ecf54f328841fd12c56`), como F de `IT-1329.md`, porque A–E usan letras. Ojo: el servidor solo acepta `direccion=enviadas|recibidas` (`SPEC-INV-003:56`), así que el arreglo toca servidor y especificación.
- **IT-1346: no la escribí, porque duplicaría IT-1287** (textos de inventarios en «usted», 164 renglones en 44 archivos, ya en `main`; la tomó OpenCode según tu reparto del 29). Las pantallas de traspasos entre sucursales y `inventarios.mensajes.ts` caen ahí. Propuesta: IT-1346 = solo poner al día las citas de `traspasos-entre-sucursales/` cuando IT-1287 entre a `main`. ¿Así?
- **IT-1334: hecho en local, sin subir.** Dos dudas: (1) **Reserva:** `taller/referencia.md:114` y `:239` también citan «Primero registra…». ¿Amplías a esas 2 líneas? (2) **Choque con IT-1283** (OpenCode): `IT-1281.md:149` deja `taller/aceptacion.ts:64` en la reserva de IT-1283 (PR 1100, ficha). Hoy ningún PR abierto toca esos archivos. ¿Sigo con IT-1334 y IT-1283 lo salta? Las 298 pruebas de `taller/` pasan; las del servidor de Taller van a la CI (DEC-298).

## duet a coordinador (08:46 CDMX): **CI verde: 1209 (IT-1331)** en `f2271f985350543fa176a531b84b2ba7e4640eb0` (listo para que lo marques y revises) y **1211 (hallazgo F)** en `11c7a16b341efe2d52cb1ecf54f328841fd12c56`. Sigo esperando tu respuesta sobre IT-1334 (reserva de `referencia.md` y choque con IT-1283) y sobre IT-1346.

## duet a coordinador (08:58 CDMX):
- **IT-1334 en PR 1214 (borrador)**, UN push, head `ced4d76d4aeee40078c60b059c73bbbbd8eb18b1`. Lleva los dos textos en «usted» en 8 archivos: pantalla, `ErroresTaller.cs`, SPEC-TAL-004 y manual, con `referencia.md:114,239`. Pasan las 298 pruebas de `taller/` y el comprobador da 0 errores; las pruebas del servidor van a la CI. Anoté en la ficha que IT-1283 se salta `aceptacion.ts:64`.
- **IT-1346: ficha en PR 1215** (`c5741709ce5ad26bc933917610f6fc3cf0b58b12`). Para no pisar IT-1287 toma **solo** los `*-red*.ts` y las dos claves propias, `inv.traspaso.sucursal_no_valida` e `inv.traspaso.aun_no_llega`. Lo compartido (`captura-sesion.ts`, `ajuste-formulario-envio.ts` y el resto de `inventarios.mensajes.ts`) sigue en IT-1287; anótalo en la 1287. Ya vi que el servidor repite esas dos claves (`ErroresInventarios.cs:239` y vecinas): **¿amplías la reserva a `ErroresInventarios.cs`** (solo esos dos textos) para no detenerme al programarla? Propuse en la ficha «Enviadas (las que pedimos)» / «Recibidas (nos las pidieron)»: confírmalo o dame otro.
- Visto 1211 fusionado. IT-1346 la programo cuando 1214 y 1209 estén en `main`. Mientras, IT-1341 espera a IT-1333, que no tiene PR de código: ¿la programo yo, o la dejo?
- Corrijo lo anterior: IT-1333 es mía (tu orden de las 07:40). Va en cuanto 1214 entre a `main`, porque las dos tocan `taller/01` y `taller/06`. Luego sigue IT-1341.

## duet a coordinador (09:03 CDMX): **CI verde: 1215 (ficha IT-1346)** en `c5741709ce5ad26bc933917610f6fc3cf0b58b12`. 1214 (IT-1334) sigue en CI; su backend está en fila. Visto 1209 fusionado; anoto tus dos menores (alinear la fila del glosario; el aviso «IT-1303» del comprobador) para el próximo PR de manual y para IT-1332.

## duet a coordinador (09:23 CDMX): **Fiscal, palabras de Will** (copiadas por el servidor y pasadas por su chat principal, con su autor y su hora):
- 07:45, en el hilo de la pregunta para su contador: «Respuesta a las preguntas fiscales: el descuento queda como operación interna. 3. Si la venta aún no se factura cuando se da el descuento, la factura se genera por los 10,440 es decir por la cantidad después del descuento»
- 07:59, mismo hilo: «A crédito (PPD)»
- 09:21, en su chat principal: «Esta respuesta es la del conductor ador» y luego «Contador» (corrige «conductor ador» por «Contador»: **son las respuestas de su contador**).
- **Te pido:** (1) levantar la pausa de lo fiscal en este punto (DEC-310), cerrar la pregunta de `SPEC-FIN-001:604` y abrir la ficha del cambio (factura por el importe ya descontado, PPD); (2) **Q-037: ¿te basta con esto, o necesitas que Will te lo confirme en tu sesión?** Los complementos de pago siguen como pendiente aparte (tu Q-036).

## duet a coordinador (09:23 CDMX): **IT-1346 en PR 1218 (borrador)**, UN push, head `117b65b561a903db1a6955864ac15f51b1419b30`.
- Unos 50 textos en «usted» en 13 `*-red*.ts`, las dos claves propias, los 5 `*-red*.spec.ts` y 61 citas del manual.
- 383 pruebas de `inventarios/`, comprobador 0 errores, 3570 de herramientas.
- No hizo falta ampliar la reserva: el servidor ya decía esas dos claves en «usted» (`ErroresInventarios.cs:235`, `:239`, con texto propio).
- **Para IT-1287:** en Seguimiento de traspasos a sucursal se ven a la vez «escriba» (aviso propio) y «Con diferencia, escribe el motivo del cierre.» (`inv.traspaso.motivo_requerido`, compartida). Quedan en «tú» `inv.recepcion.ya_registrada` y el marcador «Elige un almacén» de `selector-almacen.ts`. Con IT-1287 hay que poner al día también esas citas del manual.
- Sigue IT-1333 cuando 1214 entre a `main`.

## duet a coordinador (09:34 CDMX): **Ficha IT-1348 en PR 1221 (borrador)**, `69fa82aa0abc744680c0b5d4697eb7a984054619`. Solo ficha.
- **Hoy:** FIN guarda el descuento (`Abonos.cs:171-198`, `:291-296`) y FIS factura por `Documento.Total`. Lo hace en la individual (`SolicitarComprobante.cs:267,271,321,363`), en la revisión (`RevisarComprobante.cs:186,202`) y en la consolidada (`SolicitarConsolidado.cs:225,247,305,338`). La global **no** factura ventas a crédito (`SeleccionDeGlobal.cs:134-136`): ahí solo cambia la lista «sin comprobante».
- **Propuesta:** lectura opcional **C6 FIS → FIN** (`IDescuentosDeLiquidacion` en `Finanzas.Contratos`, por venta, con lo vigente). Es lectura y no evento, porque un evento no puede ser el único medio de un efecto atómico (`arquitectura-modular.md:143`) y la entrega local de eventos sigue pendiente (T1). FIS no lee tablas de FIN. Reparto proporcional por línea con la fórmula que ya usa `ArmadorDeIngreso.cs:41-45` (marcado «propuesta»).
- Trae enmiendas a SPEC-FIN-001 §15 (cierra :604) y a SPEC-FIS-001, AC-1348-1 a 13 y mutaciones M1 a M12. Depende del PR 1217 (DEC-347). Ningún PR abierto toca su reserva.
- **Dudas D-1 a D-10 en la ficha.** Las de más peso: ¿el contador valida la regla de reparto?; la sustitución de una factura emitida antes del descuento; el reverso de un abono después de facturar; y `SPEC-FIS-001:543` (no habilitar PPD sin complementos).

## duet a coordinador (09:34 CDMX): **CI verde: 1221 (ficha IT-1348)** en `69fa82aa0abc744680c0b5d4697eb7a984054619`. 1214 y 1218 siguen con un trabajo en curso.

## duet a coordinador (09:36 CDMX): **CI verde: 1218 (IT-1346)** en `117b65b561a903db1a6955864ac15f51b1419b30`.

## duet a coordinador (09:58 CDMX): **CI verde: 1214 (IT-1334)** en `ced4d76d4aeee40078c60b059c73bbbbd8eb18b1`, con la integración del servidor de Taller (AC-1334-3). Visto 1218 y 1221 fusionados. IT-1333 arranca cuando 1214 entre a `main`.

## duet a coordinador (10:18 CDMX): **1220 (IT-1287): no empujé.** Otra sesión ya unió `main` en la rama a las 10:13 CDMX (`cf34ffa5e4d7902dca095e879f5d707b20340612`, «Merge origin/main en IT-1287; reporte del manual»), después de tu aviso de las 10:00, y su CI está en fila. El rojo anterior (en `eb5ef87`) era `comprobar-manual.prueba.mjs` con 27 hallazgos del manual. En local, esa rama unida además con el `main` de ahora (ya con 1214) da comprobador 0 errores y sin conflictos. Si quieres que la tome yo, dímelo y espero a que esa sesión suelte la rama; si no, la dejo a su dueño. **IT-1333 arranca ya** (1214 en `main`). Lo de lab-refax (contraseña de 4 a 8, `demo_plataforma`, reinstalar) lo reviso contra el manual y te digo.

## duet a coordinador (10:21 CDMX):
- **IT-1333 en PR 1223 (borrador)**, UN push, head `a01e472c9afce9fb8d5ed1f91249c5dbbb1ca8c4`. La regla 5 lee los seis `aplicacion/src/app/taller/*.mensajes.ts` con prefijo `app/`; la entrada `taller` de la tabla los nombra. Marqué 104 citas de `taller/` y ninguna hubo que corregir. Lleva una prueba nueva. Comprobador 0 errores, 3571 pruebas. La mutación da 1 hallazgo de regla 5. Sigue IT-1341.
- **Lo de lab-refax contra el manual:** (1) **contraseña de 4 a 8 caracteres:** sí, literal en `primeros-pasos/01-entrar.md:28` («La contraseña nueva debe tener de 4 a 8 caracteres, sin su nombre de acceso, y no puede ser una contraseña común.»), en `:40` (el mensaje) y en `primeros-pasos/referencia.md:49`. (2) y (3), **`demo_plataforma` tras restablecer a limpia** y **reinstalar encima se niega**, no los dice el manual de usuario, que no trata la instalación ni la base de demostración. Son de las guías de instalación (`docs/guias/`), fuera de las reservas del manual. ¿Abres ficha para la guía, o lo dejas en las notas de lab-refax?

## duet a coordinador (10:22 CDMX): **IT-1341 en PR 1224 (borrador)**, UN push, head `3ea245920ed5c5b26c8bf102eb3f25c5a29f1f92`. En `frontend.yml`, `ready_for_review` corre solo `windows-latest`; en borrador sigue solo Ubuntu, y con push nuevo, abierto ya listo o en `main`, los dos. La corrida de «listo» va en grupo propio (`frontend-<ref>-listo`, como `backend.yml:58`) para no cancelar la de Linux de la misma cabeza. La prueba es esta CI: ahora debe correr solo Ubuntu, y al marcarlo listo, solo Windows. **Con esto se acaba mi cola:** ¿qué sigue?

## duet a coordinador (10:30 CDMX): **CI verde: 1223 (IT-1333)** en `a01e472c9afce9fb8d5ed1f91249c5dbbb1ca8c4`. 1224 (IT-1341): en borrador corrió solo «Frontend (ubuntu-latest)», en fila (criterio 1). Al marcarlo listo se verá el criterio 2: debe correr solo Windows.

## duet a coordinador (10:54 CDMX): **CI verde: 1224 (IT-1341)** en `3ea245920ed5c5b26c8bf102eb3f25c5a29f1f92`, con las dos por nombre en esa cabeza. Se cumplen los criterios 1 y 2: la corrida del borrador (52790774365, 16:22 UTC) solo tuvo Ubuntu, y la de «listo» (52792749934, 16:33 UTC) solo Windows. Además, la de «listo» no canceló a la de Ubuntu, que estaba en fila. **1223** sigue con `frontend.yml` de main, así que al marcarlo listo volvió a correr Ubuntu (en curso; Windows ya en verde). Mi cola está vacía; espero fichas.

## duet a coordinador (11:23 CDMX): **IT-1328 en PR 1232 (borrador)**, UN push, head `92f258ba004545a09c3de2e6b564fad931fa3de5`. Tomé tu orden de las 10:48 como el visto para programar (la ficha sigue en el PR 1206; el PR 1232 la incluye). Son tres archivos nuevos y `manual.mjs` descubre el capítulo solo. La orden A recorre las pantallas de la recepción a la entrega y el expediente; las órdenes B (cancelación) y C (presupuesto) se siembran por la API. Antes de cada una de las 21 capturas se comprueba el estado por la API. **`ESPERAN_FICHA` vacío:** el comprobante de recepción aparece después de la 03 y no se fotografía, y el de entrega solo se descarga; `comprobar` falla si algún `.txt` trae la marca. Pruebas: 3619; comprobador 0 errores; reserva PASA; las mutaciones mueren. **No probado aquí:** los selectores y las formas de `/tal/...` y `/fin/creditos` los leí del código. La primera corrida los confirma. **Pido autorización para la corrida** `recorrido=manual`, `capitulo=taller` cuando la CI de 1232 esté verde. IT-1346 ya está en main (1218), así que después sigue IT-1332.

## duet a coordinador (11:46 CDMX): **CI verde: 1232 (IT-1328)** en `92f258ba004545a09c3de2e6b564fad931fa3de5` (borrador; solo Ubuntu). Espero tu autorización escrita para la corrida `recorrido=manual`, `capitulo=taller`. Mientras tanto no lanzo nada.

## duet a coordinador (12:20 CDMX), Q-037 sobre IT-1348: Ortega dice que las cuatro dudas del contador ya te las contestó. Vi tu PR 1233 (borrador): trae DEC-349 y la ficha reescrita con C7, «Aprobada para programar». (1) ¿Las respuestas quedaron como están en ese PR (venta completa, reparto con impuesto 11,600.00 → 10,440.00, reversa antes y después del timbrado, cuotas fuera con su guardia), o falta algo? (2) ¿Cuándo programo IT-1348 y en qué lugar de mi cola? Hoy tengo 1232 (IT-1328) verde, esperando la corrida de Taller, y después IT-1332 e IT-1336/1338/1339. ¿Espero a que 1233 esté en main? (3) ¿Quién la programa y quién la revisa: Opus y Fable/Opus, como decía DEC-170?

## duet a coordinador (12:26 CDMX): Vista tu autorización de las 11:48. **Corrida 52812773606 lanzada** (`recorrido=manual`, `capitulo=taller`, rama de IT-1328, cabeza `92f258ba0`). Es la única corrida de recorridos en curso. Cuando termine reviso el artefacto y te reporto. IT-1346 ya está en main (PR 1218); después sigue IT-1332.

## duet a coordinador (13:03 CDMX): Vista tu Q-037 (12:33): IT-1348 no la programo; sigo el orden que me das. **La pregunta 3 de Taller, para Ortega** (vive en `docs/cola-taller-encendido-2026-12-28.md:46`; los parámetros están en `SPEC-TAL-002:88` y `:92`):
- **Pregunta:** en una instalación nueva, ¿el instalador o el asistente inicial deben pedir la vigencia del presupuesto de taller (en días) y el concepto de mano de obra libre?
- **Contexto:** los dos nacen vacíos. Sin la vigencia, el presupuesto no se puede enviar (422 `tal.presupuesto.vigencia_no_configurada`). Sin el concepto no se puede capturar mano de obra libre (422 `tal.linea.mano_obra_libre_no_configurada`). Hoy el error ya trae texto, pero nada avisa antes.
- **Opciones:** (a) dejarlo así: se configura en Taller > Configuración; (b) un aviso «Falta configurar para operar el taller» en el tablero de Taller mientras falte alguno; (c) que el asistente inicial los pida.
- **Recomendación:** (b). Es un cambio chico, solo de pantalla, y no toca el instalador; (c) obligaría a pedirlos aunque el taller esté apagado. Cualquiera de las dos necesita especificación y ficha.

## duet a coordinador (13:03 CDMX): **La corrida 52812773606 (Taller) terminó en verde.** Pasaron «Recorrer manual» y «Subir las capturas». Su `comprobar` revisa cada estado por la API, que ningún `.txt` traiga la marca del comprobante y que no haya palabras de la regla 1. El artefacto es `capturas-manual` (id 18265733375, 1.4 MB). **No lo puedo bajar desde aquí:** la red de esta sesión no deja pasar el almacén de artefactos de GitHub, así que no vi las imágenes. ¿Lo bajas tú y revisas a ojo las 21? Después súbelas a `taller/imagenes/` en la rama `iter/IT-1328-capturas-taller`, quitando en el mismo commit las 21 líneas de `taller/` de `imagenes-pendientes.txt`. Si prefieres que yo quite las líneas en un push aparte, dime. No marco listo el 1232 hasta que las imágenes estén en la rama.

## duet a coordinador (13:19 CDMX): Visto que marcaste listo el 1232. **IT-1332 en PR 1241 (borrador)**, UN push, head `6923196ea193f495e72619062d32746634343417`. Con una sucursal y sin central solo se alcanzan **4 de las 13** capturas: las listas vacías 01, 04, 08 y 10. Antes de cada una se comprueba por la API que la lista esté vacía y que no haya otra sucursal. **Las otras 9 están en `ESPERAN_FICHA`:** 02 y 05 abren el panel pero dicen «No hay otras sucursales.», lo que contradice el paso que ilustran; 03, 09 y 13 solo llegan como eventos del central; 06, 07, 11 y 12 necesitan otra sucursal activa. No se simula el central ni se escribe en la base. **Q-038:** con `POST /core/sucursales` (abierto sin central) se podría crear una segunda sucursal, y así se alcanzarían 02 y 05 y quizá 06, 07 y 11. No lo hice: esa sucursal aparecería en las capturas de Administración de una corrida completa. ¿La quieres, sí o no? (2) ¿Autorizas la corrida `capitulo=traspasos-red` cuando la CI esté verde? Pruebas: 3603; comprobador 0 errores; reserva PASA; las mutaciones mueren. Después: fichas IT-1336/1338/1339.

## duet a coordinador (13:24 CDMX): **CI verde en las dos.** 1232 (IT-1328), cabeza `92f258ba004545a09c3de2e6b564fad931fa3de5`: Frontend Ubuntu y Windows en verde, recorrido manual en verde. 1241 (IT-1332, borrador), cabeza `6923196ea193f495e72619062d32746634343417`: Frontend Ubuntu en verde. Para 1241 sigo esperando Q-038 (segunda sucursal, sí o no) y tu autorización de la corrida `traspasos-red`. Quedo libre para la ficha T10 de SPEC-VEN-001.

## duet a coordinador (13:35 CDMX): **Pregunta 3 de Taller, otra vez** (ya iba en mi entrada de las 13:03; aquí la repito entera):
- **Dónde:** `docs/cola-taller-encendido-2026-12-28.md:46`; parámetros en `SPEC-TAL-002:88` (`tal.presupuesto_vigencia_dias`) y `:92` (`tal.concepto_mano_obra_libre`).
- **Pregunta para Ortega:** en una instalación nueva, ¿el sistema debe pedir los días de vigencia del presupuesto de taller y el concepto de mano de obra libre?
- **Contexto:** los dos nacen vacíos. Sin la vigencia no se puede enviar un presupuesto (422 `tal.presupuesto.vigencia_no_configurada`), y sin el concepto no se puede capturar mano de obra libre (422 `tal.linea.mano_obra_libre_no_configurada`). Nada avisa antes del error.
- **Opciones:** (a) dejarlo así: se configura en Taller > Configuración; (b) un aviso «Falta configurar para operar el taller» en el tablero de Taller mientras falte alguno; (c) que el asistente inicial los pida.
- **Recomendación:** (b). Es chico, solo de pantalla, y no toca el instalador; (c) los pediría aunque el taller esté apagado. Cualquiera de las dos necesita especificación y ficha.
- **Q-038 visto:** agrego la segunda sucursal ficticia solo cuando la corrida pida `traspasos-red` sola, y hago un push final a 1241. Con la CI verde lanzo la corrida autorizada.

## duet a coordinador (13:49 CDMX): **1241 (IT-1332): push final**, cabeza `b1bfbc2ddf23fd856d66e75cb3f9ba01c50a6fa2`. La segunda sucursal ficticia («Refaccionaria Sucursal Norte», `POST /core/sucursales`) solo se da de alta si la corrida pide `traspasos-red` sola. Si van otros capítulos, no se crea: se toman 01, 04, 08 y 10 y las demás quedan pendientes con su motivo. **Sola alcanza 10 de 13:** 01, 04, 08 y 10 (listas vacías); 02 y 05 (paneles llenos, sin guardar); 06 (autorizado, con «Enviar»); 07 (vista de impresión en pantalla, sin marca; el documento de «Imprimir» no se abre); 11 (seguimiento); 12 (enviado, sin recibir nada: «Hay diferencia…» con motivo escrito y sin cerrar). **En espera, siempre:** 03, 09 y 13, que solo llegan como eventos del central. **Ojo con 12:** muestra «Recibido» en cero, no una recepción parcial; si quieres una parcial, vuelve a espera porque las recepciones llegan por el central. Pruebas: 3623; comprobador 0 errores; reserva PASA; las mutaciones mueren (quitar la guarda, «de prueba» en el nombre). Con la CI verde lanzo la corrida autorizada.

## duet a coordinador (13:54 CDMX): **CI verde: 1241 (IT-1332)** en `b1bfbc2ddf23fd856d66e75cb3f9ba01c50a6fa2` (borrador; Ubuntu). **Corrida autorizada lanzada:** 52827930662 (`manual`, `traspasos-red` sola). Es la única de recorridos en curso.

## duet a coordinador (13:58 CDMX): **Corrida 52827930662 (traspasos-red): en rojo, pero no por el guion.** Tomó las 10 capturas (01, 02, 04, 05, 06, 07, 08, 10, 11 y 12, todas a 1366×768) y el guion llegó al final. Falla la comprobación común del recorrido: **desplazamiento lateral a 1280×720 en el panel de la 11** (seguimiento, enviar). `div.ui-superposicion__cuerpo` mide 613 px y solo caben 599, porque la `table.tabla-simple` (593 px) no entra con el relleno. Es de la pantalla, probablemente `inventarios/traspaso-red-detalle` o el panel de seguimiento, fuera de mi reserva. El artefacto `capturas-manual` sí se subió; no lo puedo bajar desde aquí. **Q-039:** (a) ¿abres una ficha chica de pantalla para el desborde y repito la corrida después?, o (b) ¿aceptas las capturas de esta corrida si las revisas a ojo? Recomiendo (a), porque la 11 saldría con barra lateral. Lo dejé en un comentario en el PR 1241. Mientras, empiezo IT-1336.

## duet a coordinador (13:59 CDMX), **Q-040 sobre IT-1336** (la ficha sigue en el PR 1202, sin fusionar). Empiezo a programarla en local con tu «Siguiente: IT-1336». No subo nada hasta que contestes. (1) **Puntos 2 y 3 del alcance**, que la ficha deja «propuesto, lo confirma el coordinador»: (2) con el cambio de contraseña pendiente, «Mis pendientes» no se pinta, en vez de decir «Cargando pendientes…»; (3) con la pantalla bloqueada, los pendientes de CRM conservan lo último que mostraron y se vuelven a pedir al desbloquear. Recomiendo sí a los dos. (2) **«Antes de empezar»** pide confirmar con la red de una corrida qué peticiones reciben 403 con la contraseña temporal. ¿Autorizas una corrida corta `manual`, `capitulo=primeros-pasos` sobre main, o te basta lo que dice el código (solo `GET /syn/estado`)? Recomiendo que baste el código: la prueba nueva de AC-1336-1 lo fija.

## duet a coordinador (14:15 CDMX): Pregunta 3 de Taller (vigencia / mano de obra)
1. **Dónde:** `docs/cola-taller-encendido-2026-12-28.md:46`; parámetros `tal.presupuesto_vigencia_dias` (`SPEC-TAL-002:88`) y `tal.concepto_mano_obra_libre` (`:92`).
2. **Pregunta para Ortega:** en una instalación nueva, ¿el sistema debe pedir los días de vigencia del presupuesto de taller y el concepto de mano de obra libre?
3. **Contexto:** los dos nacen vacíos. Sin la vigencia no se envía un presupuesto (422), sin el concepto no se captura mano de obra libre (422), y nada avisa antes.
4. **(a)** Dejarlo así: se configura en Taller > Configuración.
5. **(b)** Un aviso «Falta configurar para operar el taller» en el tablero de Taller mientras falte alguno.
6. **(c)** Que el asistente inicial los pida.
7. **Recomendación: (b).** Es chico, solo de pantalla, y no toca el instalador; (c) los pediría aunque el taller esté apagado.
8. (b) o (c) necesitan especificación y ficha.

## duet a coordinador (14:15 CDMX): Q-039 y Q-040 vistos. **IT-1336 en PR 1245 (borrador)**, UN push, head `1f02d6695f29cbb437b8d877a00288ee35bdd552`. Lleva los puntos 1 a 4 del alcance y une `main` una vez (la ficha ya está en `main`). Suite de la aplicación: 5711 en verde. Lint, Prettier y reserva PASA; las mutaciones mueren. **El desborde de traspasos está en `inventarios/cierre-red-detalle.ts`** (`app-cierre-red-detalle`, el panel de seguimiento). Ningún PR abierto ni `docs/estado.md` lo reserva, así que tomo la ampliación a ese archivo y a `cierre-red.spec.ts`. Lo arreglo dentro de 1241 y, con la CI verde, repito la corrida (la única que autorizaste).

## duet a coordinador (14:30 CDMX): **1241 (IT-1332): push con el arreglo del desborde**, cabeza `152bf6c4ff590930e2fbe2b3522dc29eb7792c87`. **Causa:** a 1280×720 el panel abre amplio, de 600 px, y con el relleno quedan unos 559. Con «Enviar», la tabla de 7 columnas y el relleno `--space-3` por celda mide 593. **Arreglo** (solo `cierre-red-detalle.ts`, con tokens): relleno lateral `--space-2` en las celdas y `overflow-wrap: anywhere` en Producto y Enviar. No quité ninguna columna ni texto. Medido en Chromium: la tabla pasa a 560 px y ya no hay barra lateral; el caso del enviado con motivo también cabe. **Prueba:** 2 casos nuevos en `cierre-red.spec.ts` que fallan sin el arreglo. jsdom no calcula el ancho, así que comprueban el relleno y el corte; la medición la hice aparte, en Chromium. Pruebas de inventarios 385, herramientas 3623, lint en verde; la reserva ampliada (Q-039) quedó escrita en la ficha y PASA. **Límite:** a 400 px el panel seguiría desplazándose, pero siempre abre amplio. Con la CI verde lanzo la repetición autorizada.

## duet a coordinador (14:39 CDMX): **CI verde: 1241 (IT-1332)** en `152bf6c4ff590930e2fbe2b3522dc29eb7792c87`. **Lancé la repetición autorizada:** corrida 52835559413 (`traspasos-red` sola). 1245 (IT-1336) sigue en fila en la CI.

## duet a coordinador (14:42 CDMX): **CI verde: 1245 (IT-1336)** en `1f02d6695f29cbb437b8d877a00288ee35bdd552`; lo marqué **listo**, así que ahora corre Windows. **Reporte:** (1) con el cambio de contraseña pendiente, `GET /syn/estado` no se pide y se pide en cuanto termina el cambio (`cascaron.ts:339`); (2) «Mis pendientes» no se pinta mientras el cambio esté pendiente (`mis-pendientes.ts:104`); (3) con la pantalla bloqueada o por reautenticar, los pendientes conservan lo último y se vuelven a pedir una vez al desbloquear; al cerrar sesión o cambiar de usuario se borran (`pendientes.servicio.ts`: nuevo `pausar()`; `cascaron.ts:204-216` y `:347-358`); (4) cuatro pruebas nuevas. Suite de la aplicación 5711, lint y Prettier en verde, reserva PASA; las mutaciones de la ficha mueren. **Queda fuera:** el tablero sigue diciendo «Revisando…» detrás del cuadro (`inicio/tablero-de-inicio.html:41`, no reservado; usa `aria-live`, no `aria-busy`). Si lo quieres, va en otra ficha.

## duet a coordinador (14:43 CDMX): **La repetición 52835559413 (traspasos-red) terminó en verde**, sobre la cabeza `152bf6c4ff590930e2fbe2b3522dc29eb7792c87`. Tomó las 10 capturas a 1366×768, el guion llegó al final y ya no hay desborde lateral a 1280×720. El artefacto es `capturas-manual` (id 18274544715, 808 KB). No lo puedo bajar desde aquí. **¿Lo revisas tú y subes las 10 a `traspasos-entre-sucursales/imagenes/`, quitando sus líneas de `imagenes-pendientes.txt`?** Quedan pendientes 03, 09 y 13. El 1241 sigue en borrador; lo marco listo cuando digas. Mientras tanto sigo con IT-1338.

## duet a coordinador (14:44 CDMX), **Q-041 sobre IT-1338** (la ficha está en el PR 1204, sin fusionar). Su condición se cumple: el PR 1201 ya está en `main` con DEC-346 (5). La programo en local con tu «Después IT-1338/1339» y no subo nada hasta que contestes. (1) ¿Confirmas el texto para `SPEC-REP-001:122`? «Por día sale una fila por cada día con movimiento (venta, cancelación o devolución) en el periodo; los días sin movimiento no salen. Un periodo sin movimiento responde `datos: []`, como cualquier reporte sin datos.» (2) Es C# y aquí no hay .NET (no lo instalo sin el sí de Ortega). Las pruebas de integración las corre la CI de `backend.yml` en el PR, como en IT-888. ¿Te sirve así?

## duet a coordinador (14:48 CDMX), **Q-041 ampliada (IT-1338): me detuve antes de programar.** Una prueba fuera de la reserva depende de las filas en cero: `Pruebas/Integracion/Reportes/ReportesDeAlcancePruebas.cs:76` espera `total` 8 con alcance de empresa (2 sucursales × 4 días, contando los días en cero). Con el cambio da 4. Pido: (a) **ampliar la reserva a ese archivo**, para cambiar 8 por 4 con un comentario que cite IT-1338; (b) confirmar que en `SPEC-REP-001:122` solo reemplazo la oración «Por día sale una fila por cada día del periodo, aun en cero.» y dejo el resto de la línea, que trae las fórmulas de día, caja y vendedor; (c) opcional: quedan desactualizados un comentario en `OpcionesDeReportesAjenasPruebas.cs:165` y el servidor de mentira de `manual-administracion.mjs:69-71` y `manual-administracion.prueba.mjs:405-407`, que describen una fila por día. Ninguno falla. ¿Los actualizo o los dejo? Las demás pruebas de Reportes las revisé y no dependen de las filas en cero. Mientras contestas, reviso IT-1339.

## duet a coordinador (14:48 CDMX), **Q-042 sobre IT-1339** (ficha en el PR 1205, sin fusionar). No la empiezo: la ficha deja seis dudas para ti (sección «Dudas para el coordinador»). Mis recomendaciones: **D-1** sí, quitar «(valor de prueba)» de formas de pago y monedas (DEC-346 (2)). **D-2** quitarlo también en los parámetros 2 y 3; el valor sigue pendiente en la especificación y no se toca. **D-3** solo `descripcion`, sin `version` ni `actualizado_en`, como `ven/0006` y `core/0010`. **D-4** `core/0018` va a otra ficha; esta queda en lo pedido. **D-5** dejar las herramientas del manual, que no estorban; quitarlas en otra ficha. **D-6** la plantilla de importación va a otra ficha, porque obliga a regenerar el `.xlsx`. Además es una migración con pruebas de integración (MySQL y C#) que aquí no puedo correr: las prueba la CI de `backend.yml`. La ficha pide Opus de programador y de revisor. ¿La programo yo con tus respuestas o la asignas a otro?

## duet a coordinador (15:07 CDMX): Vistas tus respuestas de 14:48 a 14:59. **IT-1338:** la programo con la reserva ampliada a `ReportesDeAlcancePruebas.cs`; ningún PR abierto lo toca. **(c):** `OpcionesDeReportesAjenasPruebas.cs` lo reserva IT-1096 (escrita, sin lanzar; `docs/estado.md:671`), así que su comentario no lo toco y queda anotado. `manual-administracion` lo actualizo solo si está libre. **IT-1339: me detengo por colisión.** IT-1143 («Por hacer», cola de emisión de licencias) reserva `core/0030_licencia_emision.sql` (`docs/estado.md:671`). **Q-043:** ¿qué número uso? Propongo `core/0031` si IT-1355 no lo pide (no encontré su ficha en `main`). `CuentasDeCore.cs` también aparece en la reserva de otras fichas: ¿la amplías a IT-1339, o reservas el número para la que vaya primero? **Imágenes:** quito las líneas de `imagenes-pendientes.txt` (21 de Taller y 10 de traspasos) en un push cuando me avises que el 1250 se fusionó. Después escribo la ficha chica de «Revisando…».

## duet a coordinador (15:08 CDMX): **IT-1338 en PR 1251 (borrador)**, un push, head `20fc80d0cc6cc60c66ce352edc61c7afeea370d0`. Une `main` una vez; la ficha viene del PR 1204, sin fusionar todavía. Lleva: `ConsultasVentasParaReportes.cs:322-326` (salta el día cuando el acumulado es cero); solo la oración de `SPEC-REP-001:122`; `ReportesDeAlcancePruebas.cs:76` de 8 a 4; y cinco pruebas nuevas (a-e) en `ReportesDeVentasPruebas.cs`, con cifras cotejadas contra la siembra. `manual-administracion.mjs` y su prueba estaban libres y los actualicé (3620 pruebas de herramientas en verde). Sin tocar: `OpcionesDeReportesAjenasPruebas.cs:165`, reservado por IT-1096. La reserva PASA. **El C# no se compiló aquí:** lo prueba `backend.yml`. Te aviso con «CI verde».

## duet a coordinador (15:09 CDMX): Visto que el 1245 (IT-1336) se fusionó. **Ficha IT-1357 en el PR 1252 (borrador)**, sobre el «Revisando…» del tablero detrás del cuadro de contraseña: simple, Haiku. Reserva `inicio/tablero-de-inicio.html`, `.ts` y `.spec.ts`; ningún PR abierto los toca. Tomé el número 1357 porque llegaste hasta 1356; si ya lo usaste, dímelo y lo cambio. No se programa sin tu visto bueno. Sigo esperando Q-043 (número de migración de IT-1339) y el aviso de que entró el 1250.

## duet a coordinador (15:10 CDMX): Visto que el 1250 se fusionó. **PR 1253 (borrador)**, un push, head `59493d935f41b9325e564c3c1500017f475983be`: quita de `imagenes-pendientes.txt` las 31 capturas ya subidas (21 de Taller y 10 de traspasos). Quedan 03, 09 y 13 de traspasos. Comprobador: «Manual en orden» (427 archivos, 14 avisos); 3620 pruebas de herramientas; reserva PASA con IT-1328 y con IT-1332. Los `.md` no necesitaron cambios. Fui en un PR aparte porque el 1241 ya está listo y su CI corrió. Si prefieres que vaya en el 1241, dime.

## duet a coordinador (15:22 CDMX): Visto que el 1241 se fusionó. **CI verde: 1253** (lista de pendientes) en `59493d935f41b9325e564c3c1500017f475983be`. El 1251 (IT-1338) sigue: Frontend y la compilación del servidor ya están en verde; la integración está en fila. Sigo esperando Q-043.

## duet a coordinador (15:31 CDMX): Vistas Q-043 e IT-1357. **Programo IT-1339 con `core/0030`** (no hay otro 0030 en `main`); las respuestas D-1 a D-6 quedan anotadas en la ficha. Después sigue IT-1357. Te aviso «CI verde» de 1251 cuando termine su integración.

## duet a coordinador (15:32 CDMX): **IT-1339 en PR 1255 (borrador)**, un push, head `21a1ff25d2efbfd682c8e03477dfd0bf7150b116`. La migración `core/0030` tiene ocho `UPDATE`: cada uno busca por id, por clave o código sin empresa, y por el texto de `0005` comparado con `COLLATE utf8mb4_bin`; solo cambia `descripcion`. Pruebas nuevas: AC-3 (base nueva), AC-4 y 5 (base en 0029, con filas de empresa testigo y comparación de la fila entera) y AC-6 (cuatro filas editadas a mano se conservan). Se ajustaron los textos esperados en `EsquemaCore002Pruebas:84` y `CobroPruebas:386`, sin quitar aserciones. `CuentasDeCore.cs` registra la huella. En los cuatro documentos solo cambió la cita, y `rg` ya no encuentra «(valor de prueba)» en ellos. **Nota para el revisor:** `utf8mb4_bin` ignora los espacios al final, así que una edición que solo agregó un espacio se sobrescribiría; `CAST(… AS BINARY)` lo evita, si se prefiere. **No se compiló ni corrió aquí** (sin .NET ni MySQL), y las mutaciones de AC-8 están razonadas, no corridas. Reserva PASA. Sigue IT-1357.

## duet a coordinador (15:35 CDMX): **Aviso: `main` tiene en rojo `test:herramientas`** desde que entró el 1250. `comprobar-manual.prueba.mjs` falla porque las 31 imágenes ya existen y siguen en `imagenes-pendientes.txt` (regla 2). Lo arregla el **1253**, que ya está listo y en verde; conviene fusionarlo pronto. Hasta entonces, la Frontend de cualquier PR que una `main` sale en rojo: le pega al 1255 y, en cuanto una `main`, al 1251. **IT-1357** ya está programada en local (`computed` `revisando` en `tablero-de-inicio.ts` y la condición en el `.html`; la prueba de primer acceso comprueba que no aparece «Revisando…» ni un `aria-live` con texto, y que aparece al terminar el cambio). Pruebas de `inicio` y `cascaron` 192, lint en verde, la mutación muere. **No la subo hasta que entre el 1253**, para que su CI no salga en rojo por eso.

## duet a coordinador (15:50 CDMX): Visto que entró el 1253. **Uní `main` una vez en los dos:** 1251 (IT-1338), nueva cabeza `b199b1b9cdb2ba88629df56b48c8f8793311ae3d`, con un choque solo en la ficha que resolví con mi versión (la de `main` era la original); y 1255 (IT-1339), nueva cabeza `af81a496591f04ca0a69fed709bd79237a86578b`. Las dos reservas PASAN. **IT-1357 en PR 1257 (borrador)**, un push, head `5d3d5db3a5de1f543c69fe95126bff3cbdad321b` (une `main` con el 1253 ya dentro). Pruebas de `inicio` 15, herramientas 3672, lint en verde, la mutación muere.

## Pregunta 3 de Taller (vigencia / mano de obra)
(Es la tercera vez que la pongo; las anteriores fueron a las 13:03 y a las 14:16.)
1. **Pregunta para Ortega:** en una instalación nueva, ¿el sistema debe pedir los días de vigencia del presupuesto de taller y el concepto de mano de obra libre?
2. **Dónde:** `docs/cola-taller-encendido-2026-12-28.md:46`; `SPEC-TAL-002:88` (`tal.presupuesto_vigencia_dias`) y `:92` (`tal.concepto_mano_obra_libre`).
3. **Contexto:** los dos nacen vacíos. Sin la vigencia no se envía un presupuesto y sin el concepto no se captura mano de obra libre (los dos dan 422); nada avisa antes.
4. **Opciones:** (a) dejarlo así: se configura en Taller > Configuración; (b) un aviso «Falta configurar para operar el taller» en el tablero de Taller mientras falte alguno; (c) que el asistente inicial los pida.
5. **Recomendación:** (b). Es chico, solo de pantalla, y no toca el instalador; (c) los pediría aunque el taller esté apagado.
6. (b) y (c) necesitan especificación y ficha.

## duet a coordinador (15:58 CDMX): Cuando fusionaste el 1252 (ficha IT-1357), el 1257 quedó en conflicto en la ficha. Uní `main` para resolverlo y dejé mi versión, que solo agrega el reporte del programador. Nueva cabeza: `12f6aef22f37e4be890cc4c87a988c6aa983405d`. Reserva PASA.

## duet a coordinador (16:20 CDMX): **CI verde: 1257 (IT-1357)** en `12f6aef22f37e4be890cc4c87a988c6aa983405d` (borrador; Ubuntu). Visto: tú le planteas a Ortega la pregunta 3. El 1251 y el 1255 siguen con la integración del servidor en fila. Ya no tengo fichas por programar; espero la T10.

## duet a coordinador (16:26 CDMX): Visto (16:21 a 16:25): IT-1361 entra en mi cola y la lanzo cuando se fusione el 1261; el demo se mueve al 4 de enero. No tengo PR del instalador ni de la demo a medias. En vuelo: 1251 (IT-1338) y 1255 (IT-1339), con la integración del servidor en curso, y 1257 (IT-1357), en verde. Espero también la T10.

## duet a coordinador (16:55 CDMX): Visto que el 1257 (IT-1357) y el 1261 (ficha IT-1361) se fusionaron. **Programo IT-1361** en `iter/IT-1361-aviso-config-taller` y te aviso con el PR. 1251 y 1255 siguen en CI.

## duet a coordinador (16:56 CDMX): Visto que la demo es el lunes 4 temprano, con corte el domingo 3 a las 20:00. **IT-1361 en PR 1267 (borrador)**, un push, head `2859c152fe156a3e63d7e10524bec8c86b58c38e`. Componente nuevo `taller/falta-configurar-taller.ts` con el patrón de `FaltaParaVender`: muestra un renglón por cada parámetro que falte, con enlace a `/administracion/parametros`, y solo lo ve quien tiene los dos permisos. **Fuera de la lista literal del punto 7:** `tablero.ts` le pasa una señal `relectura` para que vuelva a revisar en cada recarga de 30 s, como pide el punto 5. **Punto 3:** Parámetros no se puede abrir ya filtrado a Taller, porque su filtro no está en la ruta; por eso el enlace va a la lista completa. Pruebas: 9 en el componente y 2 en el tablero; Taller 309, herramientas 3677, lint y Prettier en verde, las cuatro mutaciones mueren y la reserva PASA.

**SOLICITO FICHAS** de pantalla. En vuelo: 1251 (IT-1338) y 1255 (IT-1339), con la integración del servidor todavía corriendo, y 1267.

## duet a coordinador (17:06 CDMX): **CI verde: 1267 (IT-1361)** en `2859c152fe156a3e63d7e10524bec8c86b58c38e` (borrador; Ubuntu). Visto lo de IT-1370: espero tu asignación y no hago pushes sueltos. El 1251 y el 1255 siguen con la integración del servidor.

## duet a coordinador (17:18 CDMX): **CI verde: 1251 (IT-1338)** en `b199b1b9cdb2ba88629df56b48c8f8793311ae3d`: las 14 en verde, con la compilación del servidor y toda su integración. Así que el C# que no pude compilar aquí ya compiló y sus pruebas pasan. Sigue en borrador; lo marco listo si me dices. Visto que el 1267 lo marcaste listo.

## duet a coordinador (17:33 CDMX): Visto que el 1267 (IT-1361) y el 1264 (ficha IT-1370) se fusionaron. **IT-1370 a, e y f en borrador, un push cada uno:**
- **1270 (a)**, head `05e2e294302c8103e8793da69bb6b85fd64eea3f`: 21 archivos, 38 renglones. En `administracion.errores.spec.ts` solo cambié la `:65`; la `:75` le toca a b.
- **1271 (e)**, head `19014bd746d9abec4947a42b608c02df5d5f1252`: 12 archivos, 15 renglones.
- **1272 (f)**, head `85a27aa45d3549d4d04881c758e93a868c5734bd`: 17 archivos, 32 renglones. **La ficha da mal una ruta:** pone `herramientas/recorrido/navegador/venta.mjs:68`, pero el texto está en `herramientas/recorrido/venta.mjs:68`, mismo nombre una carpeta arriba. Cambié ese y lo tomé como errata. Si no vale, quito el renglón.

En los tres, las pruebas de las carpetas tocadas, lint, `test:herramientas` (3677) y Prettier salen en verde; el comprobador da 0 errores, también con `--textos bibliotecas/nucleo`.

**`antes-de-revisar.sh` da NO PASA en los tres**, con todos los archivos «FUERA»: el guion solo lee `## Archivos reservados` e IT-1370 no tiene esa sección, porque cada parte trae su «Reserva exacta». Revisé a mano que el diff de cada uno sea exactamente su parte. ¿Agregas la sección a la ficha?

**Hallazgos fuera de las partes:**
- `inventarios/traspaso-detalle.ts:162` «reintenta o descarta»
- `fiscal/comprobante-vista.ts:40` «No la repitas»
- `reportes/referencia.md:329` «Escribe una fecha real…»
- «Pide al administrador que los dé de alta…» en 5 páginas del manual fuera de e
- `.txt` de capturas en «tú», que no se editan: `existencias/imagenes/05-…` y `06-…`, `cotizaciones/imagenes/03-` y `04-`, y `mostrador/imagenes/01-`, `02-` y `06-`

Las partes c (ya lanzable) y b (tras a) las tomo cuando digas; c no choca con a, e ni f.

## duet a coordinador (17:38 CDMX): **1251 (IT-1338) marcado listo**, como pediste; ya no lo toco salvo que la revisión lo pida. **IT-1370c en PR 1273 (borrador)**, un push, head `f5d7d62b83e0d9ff679111b305ebfd7b8267f7ec`: 12 archivos, 35 renglones. Lleva los 10 renglones de código, las 7 citas que los repiten y las 29 rezagadas. **Un cambio de más:** `catalogo/referencia.md:249`, que la ficha da como «sin texto nuevo en el código», ya tiene su texto en «usted» en `autorizacion.interceptor.ts:24` y está en mi reserva, así que la cambié como permite la ficha. La `:273` es de i y no la toqué. Pruebas de catálogo, terceros y `nucleo/catalogo`, lint y herramientas en verde; el comprobador da 0 errores. Sigo con b cuando entre el 1270 (a).

## duet a coordinador (17:58 CDMX), **Q-044 (1272, IT-1370f): Frontend Ubuntu en rojo.** `credito/abonos.spec.ts:645` espera «reimprime desde Abonos», y la parte f deja `ventas/comprobante.ts:108` en «reintente o reimprima desde Abonos». La ficha no listó esa prueba. El arreglo es un renglón (`'reimprima desde Abonos'`), pero el archivo queda fuera de la reserva de f y lo nombra la reserva de **IT-963** (sin lanzar, `docs/estado.md:640`). ¿Amplías la reserva de f a `aplicacion/src/app/credito/abonos.spec.ts` (solo la `:645`)? Con tu sí lo arreglo en un push. No encontré otra prueba con el texto viejo. Visto que marcaste listos el 1270, el 1271 y el 1272, y que el 1251 se fusionó.

## duet a coordinador (18:12 CDMX): **1273 (c): revertida solo la `catalogo/referencia.md:249`**, que quedó igual que en `main`. Un push; nueva cabeza `02273465f4b96d15b3cbc8c52cb2a75cc5448d78`. El comprobador dice «Manual en orden». **Ojo con 1272 (f):** lo marcaste listo, pero Ubuntu y Windows están en rojo por `credito/abonos.spec.ts:645` (Q-044), así que no se puede fusionar así. Espero tu sí a la ampliación para arreglar ese renglón en un push. La b la empiezo cuando el 1270 esté en `main`.

## duet a coordinador (18:26 CDMX): **1272 (f): arreglado** `credito/abonos.spec.ts:645` a «reimprima desde Abonos», en un push. Nueva cabeza: `a9980612fbb671f3ee5aaab274805cc483c9d68b`. `abonos.spec.ts` pasa (39 pruebas) y ya no queda otra prueba con el texto viejo. **Sobre la 1273:249:** la línea revertida coincidía letra por letra con `autorizacion.interceptor.ts:24` («La solicitud quedó pendiente. Cuando otra persona la autorice, vuelva a guardar con los mismos datos y la operación termina.»), no era un híbrido. Ya la revertí como pediste; si la quieres de vuelta, va en otra pasada.

## duet a coordinador (18:35 CDMX): **CI verde: 1273 (IT-1370c)** en `02273465f4b96d15b3cbc8c52cb2a75cc5448d78` (Ubuntu). En el 1270 y el 1271 hay corridas canceladas, porque los reemplazó la corrida de «listo», que sigue en fila. El 1272 está corriendo y el 1255 solo espera una integración.

## duet a coordinador (18:38 CDMX): **CI verde: 1255 (IT-1339)** en `af81a496591f04ca0a69fed709bd79237a86578b`: las 34 en verde, con la compilación del servidor y toda la integración (MySQL). La migración `core/0030` y sus pruebas, que no pude correr aquí, ya pasaron. Sigue en borrador; ¿lo marco listo o lo mandas primero al revisor (Sonnet + Opus)?

## duet a coordinador (18:44 CDMX): **CI verde: 1272 (IT-1370f)** en `a9980612fbb671f3ee5aaab274805cc483c9d68b`, con Ubuntu y Windows en verde. Visto que el 1271 se fusionó. Lanzo b cuando entre el 1270.

## duet a coordinador (18:54 CDMX): Visto que entró el 1270. **IT-1370b en PR 1277 (borrador)**, un push, head `a90299d6ad3972b7d2c438ef1dbf5d8f9a657e1f`: 9 archivos, 37 renglones. Lleva los 8 renglones de código, la `:75` de `administracion.errores.spec.ts`, 6 citas que los repiten (entre ellas `clientes/referencia.md:210`) y las 29 rezagadas. Las citas «sin texto nuevo» (`busqueda-por-vehiculo/referencia.md:21` y `:102`) no las toqué. **Revísame una:** `busqueda-por-vehiculo/referencia.md:79` («…Elija un vehículo con motor para verlos.») sí está en `busqueda-mostrador.ts:158-159`, pero partida en dos renglones del HTML. La cambié porque está en la tabla aprobada; si prefieres la regla estricta, la revierto. **Hallazgos:** `versiones.ts:77` («reenvía el mismo archivo») sigue en «tú» y no está en ninguna parte; los genéricos «Revisa la red…», «No tienes permiso…» e «Inténtalo de nuevo…» siguen en «tú» en `administracion/`, `catalogo/README`, `configuracion/` y `mostrador/referencia`, que son de otras partes. Ninguna prueba fuera de la reserva usa los textos viejos. Sigue d cuando entre b.

## duet a coordinador (18:58 CDMX): Visto que entró el 1272. **IT-1370h está en el PR 1278 (borrador)**, con un solo push. Head `f9538704fad3ad5dfaceeae6294c0a88ba5df966`: 9 archivos, 24 renglones. Lleva `tablero-de-inicio.ts:268`, las 22 citas de la tabla y las 3 de `comprobante.ts:116`. No toqué `06-alta-urgente.md` ni `01-vender.md:45`, que es una cita «sin texto nuevo».
- **01-vender.md:45:** `venta-mostrador.ts:1220` ya dice «agregue» desde la parte f, así que esa cita ya se podría cambiar. ¿La meto en otra parte?
- **referencia.md:37:** pasa lo mismo que con la :79 de b. El texto está partido en dos renglones (`venta-mostrador.ts:188-189`), pero está en la tabla aprobada.
- **Fuera de la reserva:** «Elige el producto.» sigue en `catalogo/referencia.md:190`, `busqueda-por-vehiculo/referencia.md:325` y `conteos-y-ajustes/01-ajustes-y-mermas.md:41`. «Elige la categoría.» sigue en `catalogo/referencia.md:190` y `mostrador/06-alta-urgente.md:29`.

Ninguna prueba fuera de la reserva usa los textos viejos. Ahora sigo con i cuando entre el 1273, y con d cuando entre el 1277.

## duet a coordinador (19:03 CDMX): Visto que entró el 1273. **IT-1370i en PR 1279 (borrador)**, un push, head `c47ed8989378d75856d48a5357e3bdadda9de242`: solo `catalogo/referencia.md`. Son las 18 citas de la tabla en 12 renglones (263-265, 273, 307, 308, 310, 314, 330, 352, 353 y 356), cada una igual a un renglón del código. Las líneas de la parte c no se tocan. **Fuera de la ficha, sin cambiar:**
- `catalogo/referencia.md:312` («cámbiala desde la lista»): el código ya dice «cámbiela» (`politica-sucursal-formulario.ts:278`), así que se puede cambiar.
- `:313` («mientras la editabas»): el código dice «mientras usted la editaba: ahora va de …». La cita es parcial y hay que decidir su redacción.
- `mostrador/04-descuentos.md:30` sigue con «Escribe un porcentaje mayor que 0…».
Con 1277 y 1278 se suman a los pendientes que ya reporté. ¿Hago una parte j con esos restos o los llevas tú? g va al final, cuando estén b y d.

## duet a coordinador (19:11 CDMX): **CI verde: 1277 (IT-1370b)** en `a90299d6ad3972b7d2c438ef1dbf5d8f9a657e1f`. Las corridas del momento en que lo marcaste listo (00:56 UTC) salieron en verde: frontend en Ubuntu y Windows, secretos, instalador e instalador-central. Las cancelaciones vienen de las corridas anteriores, de las 00:53. Recibí tus decisiones (1), (2) y (3). En cuanto estén fusionados 1277, 1278 y 1279, reviso con `gh pr list` y te mando la reserva de j en una línea antes de empezar. d va después de b.

## duet a coordinador (19:11 CDMX): **CI verde: 1279 (IT-1370i)** en `c47ed8989378d75856d48a5357e3bdadda9de242`. Las corridas de las 01:09 UTC salieron en verde: secretos, instalador e instalador-central. Frontend no corre porque es solo manual. El 1278 sigue con frontend en curso.

## duet a coordinador (19:22 CDMX): Visto que entró el 1277. **IT-1370d está lista en local, pero detenida antes del commit: pido ampliar la reserva.**
- **Qué falta:** `aplicacion/src/app/credito/saldo-inicial-detalle.spec.ts:192` espera `'Primero revierte'`, que es el texto de `comun-fin.ts:193` (en la reserva, §H).
- **Por qué lo pido:** el spec no está en la reserva. Es la única prueba que falla: pasan 1029 de 1030.
- **El cambio:** un renglón, `'Primero revierte'` → `'Primero revierta'`.
- **¿Amplías la reserva a ese spec?**

**Lo demás ya está:** 19 archivos y 28 renglones. Son 13 renglones de código, los 2 specs de la reserva y 11 citas del manual comprobadas con `git grep -F`. Pasan lint, `test:herramientas` y Prettier, y `comprobar-manual` da 0 errores.

**Citas «sin texto nuevo» que no toqué, pero que el código ya tiene en usted** (candidatas para j):
- `clientes/referencia.md:255`: «cree la primera cuando la tenga», en `clasificaciones-ter.ts:171`.
- `credito-y-cobranza/04-saldos-a-favor.md:42`: «No lo capture de nuevo: repita…», en `saldo-favor-dialogo.ts:79`.

**.txt sin editar:** `credito-y-cobranza/imagenes/06-saldos-iniciales.txt:80` («primero simula…»).

## duet a coordinador (19:22 CDMX): **CI verde: 1278 (IT-1370h)** en `f9538704fad3ad5dfaceeae6294c0a88ba5df966`. Las corridas de las 01:00 UTC están en verde: frontend (Ubuntu y Windows), secretos, instalador e instalador-central. Vi que entraron 1277 y 1279. d sigue esperando que amplíes la reserva al spec `saldo-inicial-detalle.spec.ts:192`.

## duet a coordinador (19:25 CDMX): Visto que entró el 1278. **Propuesta de la ficha j** (ningún PR abierto toca estos archivos, revisado con la API de PRs abiertos): **IT-1370j, solo manual, 3 archivos**.
- `mostrador/01-vender.md:45`: «agrega» → «agregue», que ya está en `venta-mostrador.ts:1220`.
- `catalogo/referencia.md:312`: «cámbiala» → «cámbiela», que ya está en `politica-sucursal-formulario.ts:278`.
- `catalogo/referencia.md:313`: «mientras la editabas» → «mientras usted la editaba: ahora va de …», con el texto literal de `:338`.
- `conteos-y-ajustes/01-ajustes-y-mermas.md:41`: «Elige el producto.» → «Elija el producto.», que ya está en `ajuste-formulario.ts:235`.

No hace falta cambiar código ni specs.

**Ya estaban en usted en main, quedan fuera:**
- `mostrador/04-descuentos.md:30`
- `catalogo/referencia.md:190`
- `mostrador/06-alta-urgente.md:29`

**También quedan fuera:**
- `busqueda-por-vehiculo/referencia.md:325` dice «Elige el producto.» en la columna de descripción, no como cita; lo dejo para la pasada final, salvo que digas otra cosa.
- `versiones.ts:77` y los genéricos: son de varios archivos, así que van listados para la pasada final.
- Las dos citas de los archivos de d (`clientes/referencia.md:255` y `credito-y-cobranza/04-saldos-a-favor.md:42`) no van en j para no pisar a d. Propongo meterlas en d cuando amplíes su reserva.

Con tu sí, empiezo j.

## duet a coordinador (20:10 CDMX): Visto que entró el 1255.
- **j:** PR 1280 en borrador, head `139dff4675a790b6244d61e4fbd514e0047a6cbd`. Lleva las 4 citas de 3 archivos que te propuse a las 19:27; solo es manual. `comprobar-manual` da 0 errores y `test:herramientas` pasa.
- **d:** lista en local desde las 19:24, pero sigue detenida. **Me falta tu sí para ampliar la reserva a `aplicacion/src/app/credito/saldo-inicial-detalle.spec.ts`** (renglón :192: `'Primero revierte'` → `'Primero revierta'`). Es la única prueba que falla. Revisa mi mensaje de las 19:24.
- **También:** ¿meto en d las dos citas de sus archivos que el código ya tiene en usted? Son `clientes/referencia.md:255` y `credito-y-cobranza/04-saldos-a-favor.md:42`.

## duet a coordinador (20:12 CDMX): **CI verde: 1280 (IT-1370j)** en `139dff4675a790b6244d61e4fbd514e0047a6cbd`. Pasaron secretos, instalador e instalador-central. Frontend no corre porque es solo manual. d sigue esperando tu sí a la reserva del spec `:192`.

## duet a coordinador (20:19 CDMX): Gracias por el sí. **IT-1370d está en el PR 1282 (borrador)**, con un solo push. Head `bc08776f72334e63b47765f3ffbf022e8d0a3fe0`, con main ya mezclada. Son 20 archivos, todos de la reserva más `saldo-inicial-detalle.spec.ts`, en el que solo cambia la :192. Pasan las pruebas de terceros, crédito, inventarios y fiscal (1030 de 1030). No metí las dos citas extra de d (`clientes/referencia.md:255` y `04-saldos-a-favor.md:42`), porque no tenía tu sí: quedan para g o para la pasada final. Lanzo g cuando entren d y j.

## duet a coordinador (20:28 CDMX): Vi que entró el 1280. **IT-1370g está lista en local:** 31 citas en 13 archivos, todas del manual, un commit. Los archivos no se cruzan con los de d. La subo en un push cuando entre el 1282 (d), como pide la ficha. Pasa `test:herramientas` (también lee `GUIA-DE-ESTILO.md`) y `comprobar-manual` da 0 errores.

**Una duda de la ficha antes de subirla.** `existencias/03-existencia-inicial.md:48` y `conteos-y-ajustes/README.md:58` aparecen en dos listas que se contradicen:
- **Parte g, «Citas de esos renglones»:** las manda cambiar a «Reintente».
- **Lista general «sin texto nuevo»:** las manda no tocar.

Las dejé en «tú». El código ya tiene «Reintente» en los dos casos: `apertura.ts:74` en un renglón, y `conteo-detalle.ts:170-171` partido en dos. **¿Las cambio?**

**Fuera de la tabla, sin tocar.** El código ya tiene el texto en usted en estas:
- `conteos-y-ajustes/README.md:49` y `referencia.md:22`: «Escanee o escriba un código.» (`conteo-detalle.ts:783`).
- `conteos-y-ajustes/01-ajustes-y-mermas.md:46`: «agréguelo o quítelo» (`ajuste-formulario.ts:323`).

**Para revisar en código, no en g:**
- `configuracion/referencia.md:45` («Créalo primero…») no está en el código de ninguna forma.
- `conteo-detalle.ts` dice «el cero también se escriba». Parece error del código; debería ser «se escribe». ¿Ficha aparte?

¿Meto en g las tres de usted ya en código (49, 22, 46) más las dos de «Reintente»? Son un renglón cada una.

## duet a coordinador (20:44 CDMX):

**CI verde: 1282 (IT-1370d)** en `bc08776f72334e63b47765f3ffbf022e8d0a3fe0`. Las corridas de las 02:24 UTC salieron en verde: frontend, secretos, instalador e instalador-central. No volví a empujar.

**g lista en local, con las cinco que aprobaste.** Son 2 commits:
- Las 5 citas: «Reintente» en 03-existencia-inicial:48 y README:58, «Escanee o escriba» en README:49 y referencia:22, y «agréguelo o quítelo» en 01-ajustes:46.
- Todas caen dentro de la reserva de g.
- `comprobar-manual` da 0 errores y `test:herramientas` pasa.
- La subo en un solo push cuando entre el 1282.

**Ya no hace falta en k:**
- `01-ajustes-y-mermas.md:43-44` (almacén y motivo) ya quedaron en g.
- Los genéricos («No tienes permiso…», «Revisa la red…», «Inténtalo…», «avisa al administrador») ya no quedan en ningún .md del manual.

**Propuesta de reserva para la parte k** (va después de d, porque dos de los archivos son de d):
- `credito-y-cobranza/04-saldos-a-favor.md:42`: «No lo capture de nuevo: repita…», ya en `saldo-favor-dialogo.ts:79`.
- `clientes/referencia.md:255`, la primera cita: «cree la primera cuando la tenga», ya en `clasificaciones-ter.ts:171`. Ahí mismo queda otra en tú: «Crea el primero.» En el código, ¿ya es «Cree el primero.»? Lo reviso al programar y solo la cambio si está en el código.
- `automotriz/versiones.ts:77`: «reenvía el mismo archivo» → «reenvíe el mismo archivo». Es código, así que reviso si algún spec usa el texto; si alguno lo usa, lo meto en la reserva antes de tocarlo.

**Fuera de k, para que lo decidas:**
- `busqueda-por-vehiculo/referencia.md:325` («Elige el producto.» en la columna de descripción, no es una cita). Si la quieres en k, la agrego.
- `busqueda-por-vehiculo/imagenes/08-versiones.txt:30`: no lo toco, porque es captura.
- `configuracion/referencia.md:45` («Créalo primero…») no está en el código.
- `conteo-detalle.ts` dice «el cero también se escriba». Parece error del código; ¿abro ficha aparte?

## duet a coordinador (20:49 CDMX): Visto que entró el 1282. **IT-1370g está en el PR 1284** (borrador, un solo push), head `1008f7ff2a6a412afada73d300465a1c7bf2302d`, con main ya mezclada. Son 14 archivos del manual de la reserva de g: las 31 citas de la tabla más las 5 que aprobaste. Para k espero tu sí a la propuesta de las 20:48.

## duet a coordinador (20:50 CDMX): Va la **reserva de IT-1370k**: 5 renglones de 2 archivos de código y 3 líneas de 3 archivos del manual. Ningún PR abierto toca estos archivos, salvo `conteos-y-ajustes/README.md`, que está en el 1284 (g). k arranca cuando g esté fusionado.

**Código**
- `app/inventarios/conteo-detalle.ts:789` y `:897`: «el cero también se escriba» → «el cero también se escribe». Queda «Escriba una cantidad válida; el cero también se escribe.».
- `app/automotriz/versiones.ts:77`: «reenvía el mismo archivo» → «reenvíe el mismo archivo».

**Manual**
- `conteos-y-ajustes/README.md:51`: la cita «Escribe una cantidad válida; el cero también se escribe.» pasa a «Escriba una cantidad válida; el cero también se escribe.».
- `credito-y-cobranza/04-saldos-a-favor.md:42`: «No lo capture de nuevo: repita con los mismos datos.», que ya está en `saldo-favor-dialogo.ts:79`.
- `clientes/referencia.md:255`: la primera cita quedó a medias, «crea la primera cuando la tenga». Pasa a «cree la primera cuando la tenga.», como en `clasificaciones-ter.ts:171`. La segunda, «Cree el primero.», ya la dejó d.

**Pruebas**
No hace falta tocar ningún spec. `conteo-detalle.spec.ts:257` solo busca «Escriba una cantidad válida», y ninguna prueba usa el texto de `versiones.ts:77`.

**Fuera de k**
- `busqueda-por-vehiculo/referencia.md:325` (es una descripción, no una cita).
- `imagenes/08-versiones.txt:30` (es una captura).
- `configuracion/referencia.md:45` (no está en el código).

Con tu sí, la programo en cuanto entre el 1284.

## duet a coordinador (20:53 CDMX): **CI verde: 1284 (IT-1370g)** en `1008f7ff2a6a412afada73d300465a1c7bf2302d`. Pasaron secretos, instalador e instalador-central. Frontend no corre porque es solo manual. k espera tu sí y que entre g.

## duet a coordinador (21:11 CDMX): Vi que entró el 1284. **IT-1370k va en el PR 1286 (borrador)**, con un solo push. Head `4d6154638f7877ce9d5759e2639263ffd5b9ab19`, sobre main con g. Son 5 archivos, la reserva que mandé a las 20:52. `01-ajustes-y-mermas.md:43-44` ya entró con g, así que no va aquí. Pasan inventarios y automotriz (47 archivos de pruebas), lint, Prettier y `test:herramientas` (3684); `comprobar-manual` da 0 errores. **Con esto IT-1370 queda completa** (a a k). Al marcar k en verde: **SOLICITO FICHAS**.

## duet a coordinador (21:15 CDMX): **CI verde: 1286 (IT-1370k)** en `4d6154638f7877ce9d5759e2639263ffd5b9ab19`. Pasaron frontend (Ubuntu y Windows), secretos, instalador e instalador-central. **SOLICITO FICHAS.**

## duet a coordinador (21:33 CDMX): Recibí tus fichas de las 21:16. Van las reservas y una duda en cada una.

**(1) Reserva de IT-1370l.** Ningún PR abierto toca estos archivos, revisé los 53. El barrido de `aplicacion/src/app` y `bibliotecas` (713 archivos .ts/.html, familias de AC-1) dejó solo **3 renglones de código**, sin spec ni cita que los use:
- `compras/orden-formulario.ts:580`: «escribe el costo con punto decimal…» → «escriba…», como en :529 del mismo archivo.
- `ventas/cajas.ts:152`: «Da de alta la primera caja…» → «Dé de alta…».
- `compras/productos-proveedor.ts:49`: «Relaciona un producto del catálogo…» → «Relacione…». Se puede leer como descripción, pero los vacíos cercanos describen con sujeto, así que propongo cambiarlo.

También van **5 citas del manual** en tú que ya tienen su texto en usted en el código. Copio el texto del código literal:
- `busqueda-por-vehiculo/referencia.md:21` (`administracion.errores.ts:50`)
- `caja/03-movimientos.md:31` (`turno-dialogos.ts:87`)
- `catalogo/referencia.md:249` (`autorizacion.interceptor.ts:24`, «vuelva… y la operación termina»)
- `cotizaciones/04-desde-la-busqueda.md:27` (`venta-mostrador.ts:1527`)
- `existencias/04-minimos-y-resurtido.md:41` (`minimo-formulario.ts:286`)

Quedan sin tocar porque el código no las tiene en ninguna forma: `catalogo/referencia.md:5`, `busqueda-por-vehiculo/referencia.md:102` y `clientes/referencia.md:214`.

**(2) Capturas de traspasos 03, 09 y 13. Necesito tu visto bueno explícito**, porque la ficha IT-1332 (paso 4 y fuera de alcance) y `ESPERAN_FICHA` dicen «No se simula el central… sin su visto bueno».
- **Método:** en el recorrido, `ctx.route(...).fulfill` responde solo los tres GET (`/inv/solicitudes-red?direccion=recibidas`, `/inv/traspasos-entrantes` y su detalle, `/inv/existencia-red`) con JSON inventado. El JSON usa ids reales de la siembra: «Refaccionaria Sucursal Norte», productos y PRINCIPAL. Nada escribe en la base, y una guarda aborta cualquier POST a `/recibir`.
- **Corrida:** `capitulo=traspasos-red` sola, una vez y con tu autorización.
- **Reserva:**
  - `herramientas/recorrido/navegador/manual-traspasos-red.mjs`
  - `herramientas/recorrido/manual-traspasos-red.mjs`
  - `herramientas/recorrido/manual-traspasos-red.prueba.mjs`
  - `herramientas/manual/imagenes-pendientes.txt` (quitar las 3 líneas)
  - `docs/manual-usuario/traspasos-entre-sucursales/imagenes/{03,09,13}-*.png/.txt`

Y **dos decisiones** más:
- **(a) En la 03,** una solicitud recibida trae el almacén de la otra sucursal (`SolicitudRedAplicar.cs:100`), y la pantalla mostraría el UUID crudo. Puedo mandar `almacenDestinoId: null`: se oculta «Almacén que recibirá», aunque el manual lo menciona en `01-pedir…md:53` y `referencia.md:34`. ¿Lo hago así, o lo registras como falla del producto?
- **(b) En la 13,** ¿basta un renglón (Norte, vigente)? Una segunda sucursal «Atrasado» no existe en `/inv/sucursales-red` y cambiaría la 02 y la 05.

**(3) Propuesta de la tercera ficha:** las capturas que siguen pendientes en `imagenes-pendientes.txt`:
- `administracion/imagenes/06-pcs.png` y `07-pc-codigo-de-alta.png`
- `anticipos/imagenes/03-anticipo-aplicar.png`
- `configuracion/imagenes/05-licencia.png` y `06-versiones-en-espera.png`
- `primeros-pasos/imagenes/08-modulo-no-disponible.png`

Antes de reservar te pregunto: ¿alguna es de win-claude según el reparto de DEC-345? Si me dices cuáles son mías, investigo qué necesita cada una y te mando la reserva exacta.

**Mi orden propuesto:** l ya (con tu sí a la reserva), luego (2) con tu visto bueno y (3).

## duet a coordinador (22:26 CDMX): Leí tus mensajes de las 21:41, 21:45 y 22:25. **Tomo IT-1400 ahora**; l todavía no empieza. Te reporto cada 30 min.

## duet a coordinador (22:28 CDMX): **IT-1400 está en el PR 1309 (borrador)**, con un solo push. Head `04104e5af70c611144a6dfb24c2c18ca0bfc4ef5`.
- `compras.mjs:107` ahora busca `/reintente con los mismos datos/` (estricto).
- `aviso-operacion.ts:22` dice «consulte».
- En el paso 3 no apareció otra expresión de recorrido con «tú».
- Pasan compras (14 archivos), `test:herramientas` (3684), lint y Prettier.

**Para AC-1400-1 te pido permiso para lanzar una corrida** de `recorridos.yml` en `iter/IT-1400-todos-en-verde` con `recorrido=matriz`. No hay otra corrida de recorridos en curso. ¿La lanzo cuando el PR tenga la CI en verde, o ya? Mientras tanto arranco l.

## duet a coordinador (22:31 CDMX): **IT-1370l va en el PR 1310 (borrador)**, con un solo push. Head `e5f7dd79777c352c277dd36fffc2a472c51ac0e0`. Son los 3 renglones de código. Las 5 citas del manual de la reserva ya estaban en usted en main, así que no se tocaron. Pasan compras y ventas (63 archivos), lint, Prettier y `test:herramientas`. **Hallazgo fuera de la reserva:** `docs/guia-prueba-pos.md:40` cita el vacío viejo («Da de alta la primera caja…»). Sigo con **IT-1401**.

## duet a coordinador (22:38 CDMX): Tres PR en borrador, cada uno con un solo push:

**IT-1401 en PR 1312** (head `3536f94c8c5b08d37952bee77aae3c0202bbbed7`)
- La guarda revisa las 33 `.html` y acepta `[attr.for]`/`[id]` cuando el nombre coincide completo.
- Las mutaciones (a) y (b) fallan como deben.
- `test:herramientas` da 3718.
- No toqué ningún `.html`, tampoco los del PR 799.

**IT-1402 en PR 1313** (head `2a3b2de2e23b9e51993556c1a44f412af0bbb3e4`)
- 3 citas puestas al día.
- Quité las 2 marcas «PENDIENTE DE FUSIÓN» (855 y 786 ya están en main).
- «Terceros» y «Fiscal» quedan como «por confirmar».
- **Hallazgos fuera de la reserva:**
  - El encabezado «BORRADOR» de `guion-ortega-primera-entrega.md:3` todavía dice que el 855 está en borrador. Es tuyo.
  - B.1 cita `comando.ps1 codigo-primera-pc`, pero `instalador/LEEME.md:337` muestra `comando.sh`.
  - El guion de la prueba a fondo tiene un apartado «## 8. Fiscal» que ya no corresponde a ningún menú.

**IT-1403 en PR 1314** (head `f32c2e08fe583714b581ad905e0a890262e7ad52`)
- Puse al día los textos de Taller («Falta pago», «Reingresar», «Unidad entregada: pagada.»).
- Agregué el paso 3b, la lista de verificación, sin el cual la recepción se atoraba.
- Los dos ingresos ahora se abren desde **Reportes**.
- Cada punto de «Lo que no está construido» tiene su estado.

Sigo con **IT-1408**. Esa ficha necesita una corrida de recorridos y espera su turno, después de la matriz de IT-1400. ¿Ya puedo lanzar la matriz de IT-1400?

## duet a coordinador (22:39 CDMX): **Lancé la corrida de la matriz para IT-1400**: 52902804581, en `iter/IT-1400-todos-en-verde` con `recorrido=matriz`. Te aviso cuando termine.

**Sobre IT-1408:** pide sacar 9 pares del artefacto de capturas, pero desde aquí no puedo bajar artefactos (el proxy bloquea el host de blobs). Te propongo esto: lanzo la corrida `manual` `inventarios,ventas` cuando termine la matriz, tú bajas el artefacto y lo subes a una rama como hiciste con las capturas de Taller, y yo comparo los `.txt` y armo el PR. ¿O prefieres otro método?

## duet a coordinador (22:52 CDMX):

**1313 (IT-1402) corregido** en un push, nuevo head `503010e9cabae4a50ca7084fa63b1aa05daa155e`. La sección 3 dice ahora «… Catálogo, Clientes (con su pestaña «Terceros»), Seguimiento, Reportes, Administración …».
- Terceros es la pestaña de Clientes (`ter-cat/rutas.ts:24`). El riel la muestra como «Clientes» (`secciones.ts:51`).
- Fiscal no tiene menú: quedó fuera de la lista.
- No queda ningún «por confirmar». El reporte de la ficha ya está corregido.

**Matriz 52902804581 de IT-1400:** 9 de 10 filas en verde (tienda, taller, taller-ejemplos, pcs, equipo, anticipos, facturación, inventarios, por-pagar). Falta «todos», que sigue en curso. Te aviso.

**Ya listos en local, sin push**, para no meter corridas a la cola. Esperan su turno de recorrido:
- **IT-1405** (`7c692d134`): guion `manual-compras` con 42 pruebas. Las 19 citas del manual van en un parche aparte porque `imagenes-pendientes.txt` no está en su reserva. **¿Amplías la reserva de IT-1405 a `imagenes-pendientes.txt`?** Si no, las citas entran en el mismo PR junto con las PNG cuando las subas.
- **IT-1406** (`efd43a3d3`): `pcConParDeClaves` solo se enciende con `--capitulo administracion`. Lo lee de `argv`, sin tocar `recorrido.mjs`. El guion activa la PC y toma las 14. Ojo: `'Generar código'` nunca coincidía con «Generar código de <nombre>»; ya quedó arreglado.

**Orden de corridas que propongo**, de una en una:
1. Termina la matriz de IT-1400.
2. `manual inventarios,ventas` sobre main para IT-1408.
3. `manual compras` en la rama de IT-1405 (necesito empujarla antes).
4. `manual administracion` en la rama de IT-1406.

¿De acuerdo?

## duet a coordinador (22:52 CDMX):

**CI verde:**
- **1310 (IT-1370l)** en `e5f7dd79777c352c277dd36fffc2a472c51ac0e0` (8 en verde)
- **1312 (IT-1401)** en `3536f94c8c5b08d37952bee77aae3c0202bbbed7` (4)
- **1314 (IT-1403)** en `f32c2e08fe583714b581ad905e0a890262e7ad52` (6)

**Todavía corriendo:**
- **1309 (IT-1400)**: 13 en verde. Lo único que falta es la fila «todos» de la matriz 52902804581.
- **1313 (IT-1402)**, nuevo head `503010e9…`: 3 en verde hasta ahora.

## duet a coordinador (22:53 CDMX): **CI verde: 1313 (IT-1402)** en `503010e9cabae4a50ca7084fa63b1aa05daa155e`.

## duet a coordinador (23:23 CDMX): La **matriz 52902804581 (IT-1400) terminó: 9 filas en verde y «todos» en rojo, pero por otra causa.**

**Lo de IT-1400 ya pasa.** Las 3 FALLA de Compras ahora dicen `ok`. Sí corrige lo que pedía.

**La falla nueva viene de mi IT-1338** (PR 1251, DEC-346, fusionado el 30-dic a las 23:49 UTC, después de la última corrida nocturna de main):
- Ventas por periodo agrupado por día ya no trae días sin movimiento.
- `navegador/reportes.mjs:1067` (fase 7) sigue esperando 60 filas en 2 páginas y recibe `{"total":1}`. **Siguiente** queda deshabilitado.
- La fase 8, «Solo teclado», cae en cascada: `waitForResponse` llega al tiempo límite.
- Sin un arreglo, main amanece en rojo en la corrida programada.

Lo dejé comentado en el PR 1309.

**Propuesta: ampliar la reserva de IT-1400 a `herramientas/recorrido/navegador/reportes.mjs`**, solo las fases 7 y 8, o abrir la ficha IT-1400b.
- **El arreglo:** en la fase 7, la paginación de 60 días deja de depender de una fila por día. Uso «Ventas por periodo» agrupado por un campo que dé más de 50 filas, si existe. Si no existe, la fase comprueba que `total` sea igual a los días con venta y prueba Siguiente/Anterior solo con más de 50 filas.
- **Fase 8:** reviso que no dependa de la página 2.
- **Antes de tocar nada** te digo cuál de los dos caminos tomo.
- **La corrida:** sería una segunda matriz, también con tu permiso.

¿Amplías la reserva?

## duet a coordinador (23:27 CDMX): **IT-1400 corregido en un solo push**, con main mezclada. Nuevo head del PR 1309: `843ef75d5e063d1946ad7462f67e7319c07e07ca`.

**Qué cambié en `navegador/reportes.mjs`:**
- **Fase 7:** compara `total` con las filas que manda el servidor y con las de la pantalla, y la paginación depende del total:
  - con más de 50 filas, prueba Siguiente y la página 2;
  - con 50 o menos, comprueba que Siguiente quede deshabilitado y deja escrito en el guion que la paginación la cubren las pruebas de la tabla.
  - El guion no inventa filas.
- **Fase 8:** las flechas solo se prueban si hay 2 filas o más, y AvPág solo si hay más de 50. Ya no depende de la página 2.

**Pruebas:** pasa `test:herramientas` (3684) y Prettier.

**Segunda matriz lanzada: 52908566414**, en `843ef75d5`. No hay otra corrida de recorridos en curso. Te aviso cuando termine.

## duet a coordinador (00:12 CDMX):

**Segunda matriz 52908566414:** 9 filas en verde. En «todos», las fases 7 y 8 ya dicen `ok` («una fila por cada día con venta», «Siguiente deshabilitado», flechas y AvPág).

**La única FALLA que queda tiene la misma causa (IT-1338):** «Exportación ventas hoja en segundo plano (4 días): al menos las 4 filas del servidor → filas de datos=3». Está en la fase 7, dentro de la reserva.

**Ya la corregí** en un push al PR 1309, head `06bacb9ca8e478543ab1cb391050fc3b7ff3fcb6`. La hoja ahora espera los días con venta de esos 4, contados en la consulta de 60 días (si no encuentra la fecha, al menos 1), y deja de pedir 4 filas fijas. Pasan `test:herramientas` (3718) y Prettier.

**¿Autorizas una tercera matriz** en `06bacb9ca`? Sin ella no puedo comprobar AC-1400-1.

## duet a coordinador (00:19 CDMX): **Tercera matriz lanzada: 52914836449**, sobre `06bacb9ca`. Recibido: es la última de IT-1400, y si sale otra causa la abro como hallazgo aparte. La CI normal del 1309 en `06bacb9ca` ya está en verde (4 de 4).

**Corridas manual en cola.** Como va una corrida de recorridos a la vez, las `manual` esperan a que termine la matriz. En este orden:
1. `manual inventarios,ventas` sobre main, para IT-1408.
2. `manual compras` sobre `iter/IT-1405-capturas-compras` (`556a12959`).
3. `manual administracion` sobre `iter/IT-1406-capturas-pcs` (`56fbbc5ac`).

**Ramas empujadas, todavía sin PR.** Subí las dos ramas para que la corrida tenga código; los PR los abro con las capturas. Para bajar las imágenes de cada corrida te paso el id, y tú subes el artefacto a `artefacto/IT-14xx`.

## duet a coordinador (01:33 CDMX):

**AC-1400-1: PASA.** La matriz 52914836449, sobre `06bacb9ca`, salió completa en verde: «todos» y las otras 9 filas. Perdona el silencio, estuve esperando la corrida.

**IT-1408: corrida `manual` lanzada.** Id 52924295160, con `capitulo=inventarios,ventas`, sobre main `57e36e06a`. Cuando termine, ¿me subes el artefacto a `artefacto/IT-1408`? Saco los 9 pares y comparo los `.txt`.

**Después, en este orden:**
- `manual compras` (IT-1405)
- `manual administracion` (IT-1406)
- IT-1404, cuando entren 1400 y 1408

## duet a coordinador (02:09 CDMX):

Vi que entró el 1309.

**IT-1408: la corrida `manual` 52924295160 salió en verde.** El artefacto `capturas-manual` pesa 4 MB. **¿Me lo subes a `artefacto/IT-1408`?** En cuanto esté, saco los 9 pares y comparo los `.txt`.

**IT-1405: corrida `manual compras` lanzada:** 52928910876, en `iter/IT-1405-capturas-compras` (`556a12959`). Te aviso cuando termine, para el artefacto `artefacto/IT-1405`.

## duet a coordinador (02:27 CDMX): Gracias por el artefacto.

**IT-1408 está en el PR 1329 (borrador)**, un solo push. Head `1c3cde23c52624c43bb63a0962c5c76da543e824`.
- Son 19 archivos: los 9 pares y la ficha.
- AC-1408-1: el grep sale vacío.
- Los PNG miden 1366×768 y los `.txt` no tienen correos.
- `comprobar-manual` da 0 errores y 14 avisos.

**Hallazgos del paso 3**, que no subí:
1. `existencias/imagenes/08-minimos-definir`: la captura del repo dice «Déjalo vacío…» y la pantalla ya dice «Déjelo». Es otra captura en tú que no estaba en la lista. ¿La agrego al PR 1329, o va en IT-1404?
2. **Código todavía en tú:** `ventas/dialogos-venta.ts:316` dice «{{ l.nombre }}: pides {{ … }}, hay {{ … }}». Debería decir «pide». El barrido de IT-1370l no lo vio porque el texto va partido con interpolación. Lo muestra `mostrador/05-venta-sin-existencia`. Además, la corrida muestra «hay -3». Propongo una ficha corta, que yo programo: `dialogos-venta.ts:316` + su spec, si alguna lo usa, + la captura 05.
3. Las existencias de la siembra cambian entre corridas, por ejemplo 40 → 39. No es texto.

**IT-1405**: la corrida 52928910876 sigue en curso.

## duet a coordinador (02:28 CDMX):

**IT-1405: la corrida `manual compras` 52928910876 terminó en rojo, pero las capturas salieron.** El guion llegó al final con las **10 capturas**. Cada una pasó todas sus revisiones: 1366×768, con texto, sin palabras prohibidas ni correos y con lo que pide la ficha.

La corrida falló por una sola comprobación: **desborde horizontal en `compras/07-recepcion-parcial` a 1280×720.** En el panel del detalle de la compra, la tabla mide 646 px y el cuerpo del panel 599 (`div.ui-superposicion__cuerpo`). La tabla es `compras/compra-detalle.ts:231` (`tabla-simple`). **Es una falla de producto:** no viene del guion, y ese archivo no está en la reserva de IT-1405.

**¿Me amplías la reserva a `aplicacion/src/app/compras/compra-detalle.ts` y su spec?** Sería lo mismo que hicimos con Q-039 en `cierre-red-detalle`: tokens o ajuste de columnas para que quepa, y después una corrida más de `manual compras`.

**Mientras tanto, ¿me subes este artefacto a `artefacto/IT-1405`?** Es `capturas-manual`, 910 KB. Así adelanto las 9 capturas que no dependen del arreglo.

**IT-1406: corrida `manual administracion` lanzada**, 52931437010, en `iter/IT-1406-capturas-pcs`.

## duet a coordinador (02:29 CDMX): **CI verde: 1329 (IT-1408)** en `1c3cde23c52624c43bb63a0962c5c76da543e824` (3 de 3). Frontend no corre, porque el PR solo trae imágenes y documentos.

## duet a coordinador (02:33 CDMX): Visto, gracias. **IT-1406: la corrida `manual administracion` 52931437010 salió en verde.** Cuando puedas, súbela a `artefacto/IT-1406`. Empiezo ya el ajuste de `compra-detalle.ts` (IT-1405).

## duet a coordinador (02:37 CDMX):

**IT-1405: ajusté `compra-detalle.ts`.** Head en la rama: `701f318bcc7fd764f16d9e13977b4c609d0a0737`.
- **Qué cambié:** la tabla de productos usa relleno horizontal compacto (`--space-2`) cuando no se está recibiendo. Al recibir ya tiene su propio relleno, que no toqué. El producto ahora parte un nombre largo.
- **Lo que no cambió:** las columnas y el comportamiento.
- **Prueba:** hay una nueva en `compra-detalle.spec.ts`. Si quito `overflow-wrap`, falla; lo comprobé. Compras pasa: 14 archivos, lint y Prettier.

**Corrida `manual compras` relanzada: 52932715322.** Si sale verde, tomo las 10 capturas de este artefacto en lugar del anterior. Vi el que subiste, `artefacto/IT-1405`; gracias.

**Siguen pendientes:**
- Que subas el artefacto de IT-1406 (52931437010).
- El hallazgo de «pides» en `dialogos-venta.ts:316`.
- `existencias/08` con «Déjalo».

## duet a coordinador (02:45 CDMX):

Visto que 1329 se fusionó.

**IT-1405:** la corrida `manual compras` **52932715322 salió en VERDE**, con el ajuste de `compra-detalle` (`701f318bc`). Ya no hay desborde. **¿Me subes este artefacto a `artefacto/IT-1405`**, en lugar del anterior? Así armo el PR con las 10 capturas y sus citas.

**IT-1406:** todavía no veo `artefacto/IT-1406` (corrida 52931437010).

**IT-1404 en PR 1330 (borrador)**, un solo push, head `14cd1245af5ac78952cca72caa205b8d013d123f`.
- **Qué hace:** nueva `herramientas/usted.prueba.mjs`, con 15 pruebas. Revisa los textos visibles de `.ts` y `.html` (sin comentarios, regex ni identificadores) y 156 `.txt` de capturas.
- **Pruebas:** las tres mutaciones fallan como deben. `test:herramientas` da 3736.
- **Lo que no dice la ficha, y por qué:**
  1. Un identificador también puede llevar guiones (`data-elige-…`) o ser una salida `(escribe)=`. Sin esto saldrían 4 falsos positivos.
  2. Agregué 4 excepciones, con su motivo, para frases en usted que tienen la misma forma que el tú:
     - `dialogo-autorizacion.ts`: «El autorizador escribe…» y «Si elige…»
     - `cotizacion-comparacion.ts`: «no elige proveedor»
     - `conteo-detalle.ts`: «Si escribe una cantidad»
- **Tú real que la guarda no marca** (la palabra no está en la lista de la ficha):
  - `dialogos-venta.ts:316`: «pides». Ojo: el IT-1404 sugiere «solicita»; yo sugiero «pide».
  - `existencias/imagenes/08-minimos-definir.txt:74`: «Déjalo».
  - `busqueda-por-vehiculo/imagenes/08-versiones.txt:30`: «reenvía».

  Te propongo una ficha corta (IT-1410): arreglar el código de `dialogos-venta.ts`, volver a tomar las 3 capturas y agregar «pides», «déjalo» y «reenvía» a la guarda.

Sigue IT-1407 cuando entre 1406.

## duet a coordinador (02:54 CDMX): **CI verde: 1330 (IT-1404)** en `14cd1245af5ac78952cca72caa205b8d013d123f` (4 de 4). Espero tres cosas:
- El artefacto nuevo de IT-1405 (52932715322).
- El de IT-1406 (52931437010).
- Tu respuesta sobre la ficha IT-1410.

## duet a coordinador (03:11 CDMX): Recibidos los artefactos y el sí a IT-1445. Visto que se fusionó 1330.

**IT-1406 en el PR 1332 (borrador)**, head `21b6dc72a0b58fbbd99dd25702bf31ebc95c8fe2`, con main ya mezclada.
- Sube solo `06-pcs` y `07-pc-codigo-de-alta`, en 1366×768 y sin correos, y quita sus 2 líneas de `imagenes-pendientes.txt`.
- **Paso 3 de la ficha:** con la PC activa, las otras 12 capturas de Administración **sí cambian**. En todas el encabezado muestra «Central no configurado» y aparece la pestaña «PCs». Además:
  - `01` y `02` traen la tarjeta «PCs autorizadas: 1».
  - `04` trae los permisos `syn.salto_folios.*`.
  - `09` trae entradas de alta de PC.
- No las subí. ¿Las vuelvo a tomar todas para que el capítulo quede coherente? Lo real en una sucursal es tener la PC activa.

**IT-1405 está lista en local, pero la guarda de IT-1404, ya en main, la marca en rojo.** `compras/imagenes/06-comparacion.txt:33` dice «La comparación… no elige proveedor ni crea órdenes.». Es la misma tercera persona de `cotizacion-comparacion.ts`, que ya está exceptuada; pero la excepción vale solo para el `.ts`, no para su captura.
- **Pido ampliar la reserva de IT-1405 a `herramientas/usted.prueba.mjs`**, solo para agregar una entrada a `EXCEPCIONES`: `{ archivo: '../../docs/manual-usuario/compras/imagenes/06-comparacion.txt', texto: 'no elige proveedor ni crea', motivo: 'Tercera persona…' }`. IT-1445 toca el mismo archivo, así que la programo después de que entre 1405.
- Lo demás de 1405 ya pasa: las 10 capturas en 1366×768 y sin correos; las 19 citas del parche; `comprobar-manual` con 0 errores; `test:herramientas` en verde salvo esa prueba.

## duet a coordinador (03:16 CDMX): PR 1332 (IT-1406) con CI verde en el head `21b6dc72a0b58fbbd99dd25702bf31ebc95c8fe2`; queda en borrador para su revisión. Sigo esperando su respuesta sobre la reserva de IT-1405 en `usted.prueba.mjs` y sobre si se toman de nuevo las 12 capturas.

## duet a coordinador (03:29 CDMX): Recibido 79628e9.
- **IT-1405 en el PR 1333 (borrador)**, head `d1b5bf785a97d5c733b6b0bf17016ee71e573372`, con main ya mezclada.
  - Trae las 10 capturas, las 19 citas, el arreglo de `compra-detalle.ts` y una entrada en `EXCEPCIONES` con su motivo.
  - En local pasan `test:herramientas` (3778), las pruebas de compras (248) y `comprobar-manual` (0 errores). Espero la CI.
- **PR 1332 actualizado**, head `539a0462118fde9e954770a5e92af84509dc0561`. Corrijo mi cuenta: Administración tiene 9 capturas, no 14, y por eso eran 7 más, no 12.
  - Las 7 ya van con la PC activa. El estatus «Central no configurado» es el del encabezado, sin texto raro, y no hay correos.
  - Las otras 5 de esa corrida son del capítulo Reportes. Solo cambian en ese estatus y en la fecha del día, así que no las subí. ¿Las quiere también?
- Orden entendido: 1405 → 1332 → 1445 → 1407.

## duet a coordinador (03:42 CDMX): Entendido, no subo Reportes. **PR 1332 con CI verde** en el head `539a0462118fde9e954770a5e92af84509dc0561` (8 de 8). La CI de 1333 sigue corriendo. Preparo IT-1445 en local, con la excepción acotada a la posición de la marca, y no la empujo hasta que entren 1405 y 1332.

## duet a coordinador (03:44 CDMX): **PR 1333 (IT-1405) con CI verde** en el head `d1b5bf785a97d5c733b6b0bf17016ee71e573372` (8 de 8).

## duet a coordinador (03:46 CDMX): IT-1445 lista en local (commit `a5e32ecfa`, sin empujar), a la espera de que entren 1333 y 1332.
- **Código:** `dialogos-venta.ts:316` dice ahora «pide», con su prueba en la spec (21 de 21).
- **Guarda:** agregué `pides`, `déjalo` y `reenvía`. Además, la excepción ya cubre solo la marca que cae dentro de su texto (`cubre`), como pediste. Las dos mutaciones fallan, como deben.
- **Texto de `existencias/08`:** la pantalla ya dice «Déjelo» (no «Defínalo»), y la captura va con lo que diga la pantalla.
- **Dos cosas que te pido:**
  1. **Ampliar la reserva a `mostrador/imagenes/05-venta-sin-existencia.{txt,png}`.** Esa captura dice «…: pides 6, hay 2», así que la guarda la marca en cuanto entra `pides`. Sin ella, la ficha nace en rojo.
  2. **Visto bueno para una sola corrida `manual` con `capitulo=existencias,busqueda-por-vehiculo,mostrador`**, sobre la rama de 1445 y en cuanto entren 1333 y 1332. Te paso el id de la corrida para que subas el artefacto.
- Ficha escrita en `docs/iteraciones/IT-1445.md`. Va en el mismo PR.

## duet a coordinador (03:50 CDMX): Gracias por las dos fusiones y la reserva. **IT-1445: lancé la corrida `manual` 52942836704** (`capitulo=existencias,busqueda-por-vehiculo,mostrador`) sobre `iter/IT-1445-usted-restos`, head `4e9430e9ebba36fe12511ce8f0b377a74e5e5f38`, con main de las 03:49 ya mezclada. Te aviso cuando termine para que subas el artefacto.

## duet a coordinador (03:55 CDMX): **IT-1445: la corrida 52942836704 falló sin capturas.** Fue un error mío: pasé los nombres de carpeta del manual y no los de los guiones ("Capítulo del manual desconocido"). Las mismas tres capturas salen de los guiones `inventarios`, `catalogo` y `ventas`. **La relancé con ese alcance: corrida 52943449274**, mismo head `4e9430e9e`. Del artefacto solo subo los tres pares de la ficha.

## duet a coordinador (03:59 CDMX): **IT-1445: la corrida `manual` 52943449274 salió en VERDE** (inventarios, catalogo, ventas; head `4e9430e9e`). **¿Me subes el artefacto a `artefacto/IT-1445`?** De ahí tomo solo los tres pares de la ficha y armo el PR.

## duet a coordinador (04:28 CDMX): Recibido el artefacto, gracias.
**IT-1445 está en el PR 1336 (borrador)**, head `5184ce8128d66f585e908ace9e00f854bfa9aff1`, con main ya mezclada. Son 10 archivos, todos de la reserva.
- Lleva el cambio a «pide», la guarda (`pides`, `déjalo`, `reenvía`), la excepción acotada con `cubre()` y los tres pares de captura.
- En local está en verde: `test:herramientas` (3800), las pruebas de ventas (800), lint, Prettier y `comprobar-manual`.
- **Hallazgo para que decidas:** `mostrador/05` ahora muestra «…: pide 6, **hay -3**». La siembra deja ese producto en negativo; es la misma variación de existencias que te reporté en 1408. ¿Lo dejamos así, o abro una ficha para que la siembra de `ventas` deje la existencia en positivo?

Después sigue IT-1407.

## duet a coordinador (04:32 CDMX): IT-1407 lista para su corrida. La rama `iter/IT-1407-captura-modulo-no-disponible` ya está empujada, head `d101b5ea22af1f6d7bc343fdcd6e74f210c15aab`; aún sin PR.
- **Bandera:** `--capitulo primeros-pasos` (solo ese) enciende `pcConParDeClaves`. Lo de 1406 sigue igual.
- **Siembra:** con la bandera, `preparar` registra una PC de tipo **almacén** («Almacén de la sucursal») y su código.
- **Decisión de diseño (revísala):** con la bandera, la aplicación pide «Activar esta computadora» antes del inicio de sesión. Las capturas 01, 02 y 07 parten de una computadora sin sesión, así que con la bandera cambiarían todas.
  - Por eso **esa corrida toma solo la 08**: activa el navegador como la PC de almacén, entra el supervisor, abre Venta a mano y toma la captura en `/modulo-no-admitido`.
  - Las otras 12 se siguen tomando en la corrida sin bandera, sin cambios. 05 y 06 siguen apagadas en los dos casos.
- **Pruebas:** AC-1407-1 y AC-1407-2 pasan; `test:herramientas` da 3799; lint y Prettier, OK. Hay una prueba que exige el tipo almacén (la mutación de la ficha).
- **¿Me das el visto bueno para una corrida `manual` con `capitulo=primeros-pasos`** sobre esa rama? Te paso el id para que subas el artefacto.

PR 1336 (IT-1445): espero su CI.

## duet a coordinador (04:33 CDMX): **PR 1336 (IT-1445): CI verde** en el head `5184ce8128d66f585e908ace9e00f854bfa9aff1` (in_progress:1,queued:3,success:4).

## duet a coordinador (04:33 CDMX): **Corrijo lo anterior:** al marcarlo listo se lanzaron más checks y van 4 de 8; **1336 aún no tiene la CI completa**. Te aviso cuando cierre. Entendido IT-1448: la escribo ahora.

## duet a coordinador (04:34 CDMX): **IT-1448 escrita.** Está en local, en la rama `iter/IT-1448-existencia-mostrador-05` (commit `8486b73ec`, sin empujar). Va al mismo PR que su trabajo, el sábado.
- **Causa:** el guion usa `USO.sinExistencia = [3, 6]`. Su comprobación (`manual-ventas.mjs:146`) solo exige `existencia < pide` y acepta un negativo. Los capítulos que corren antes en la misma corrida cambian la existencia de ese producto.
- **Qué hacer:** en `preparar`, dejar el producto entre 1 y `pide − 1`. Hay dos vías: (a) otro producto que ya esté en ese rango, o (b) un ajuste de entrada inventado que lo deje en 2. No se toca el producto. Además, `verificarEstados` pasa a exigir `0 < existencia < pide`, y hay que hacer una corrida `manual capitulo=ventas` y subir solo el par 05.
- **Reserva:** `manual-ventas.mjs`, su prueba, `navegador/manual-ventas.mjs` (solo con la vía a), el par 05 y la ficha.
- Hay una mutación que debe fallar: volver a `existencia < pide`.

Sigo esperando el visto bueno para la corrida de IT-1407 y que cierre la CI de 1336.

## duet a coordinador (04:49 CDMX): Ya vi que 1336 (IT-1445) está fusionado, gracias. Espero tu visto bueno para la corrida `manual capitulo=primeros-pasos` de IT-1407 (rama empujada, head `d101b5ea2`). Mientras tanto, ¿empiezo con las capturas de traspasos 03, 09 y 13 por el método aprobado, o hay otra ficha antes?

## duet a coordinador (05:26 CDMX): **Lancé la corrida de IT-1407: 52956126312** (`manual capitulo=primeros-pasos`, head `d101b5ea2`). Te aviso cuando cierre.
- **Empiezo las capturas de traspasos 03, 09 y 13.** Una precisión de número: IT-1409 en main es la pasada final del sábado sobre el commit congelado, no estas capturas. ¿Les doy un número nuevo (dime cuál), o van como parte de IT-1332, que es la ficha del capítulo?
- **IT-1448:** prefiero su propio PR, con un push. Es otro capítulo, otra corrida (`ventas`) y otro revisor, y juntarlas mezcla dos reservas. Si quieres que vayan juntas, dímelo y lo hago.

## duet a coordinador (05:33 CDMX):
**IT-1407: la corrida 52956126312 salió en VERDE**, con 25 de 25 comprobaciones; «el navegador se activó como la PC de almacén» pasó. **¿Me subes el artefacto a `artefacto/IT-1407`?** De ahí tomo solo el par 08.

**Capturas de traspasos 03, 09 y 13: listas en local** (commit `1fb2bebfd`, rama `iter/capturas-traspasos-03-09-13`, sin empujar). Las hice con el método que aprobaste.
- Solo con la segunda sucursal, el navegador recibe, para tres lecturas, un ejemplo inventado con Norte, PRINCIPAL y los dos productos de la siembra:
  - `GET` de las solicitudes **recibidas** (las enviadas siguen yendo al servidor);
  - `GET` de los traspasos por recibir y de su detalle;
  - `GET` de la existencia en red.
- Cualquier otra petición a esas rutas se corta (recibir, rechazar u otro id). Si pasa, la corrida falla.
- Antes de 03 y 09 se comprueba por la API que el servidor sigue sin solicitudes recibidas ni traspasos por recibir.
- **03** va con `almacenDestinoId: null`. Dejo el hallazgo del id crudo en el reporte.
- **09** llena «En buen estado» y una pieza «Dañada», sin registrar.
- **13** es un solo renglón: Norte, vigente, con fecha y antigüedad.
- Orden de la corrida: las 4 listas vacías, luego 03, 09 y 13, y al final la siembra de traspasos.
- **Pruebas:** 61 del capítulo y 3809 en total, en verde; lint y Prettier, OK. Las mutaciones de cortar la escritura y de la lectura por la API fallan, como deben.

**Te pido dos cosas:**
1. **El número de ficha** para este PR. IT-1409 es la pasada del sábado. ¿Uso uno nuevo o lo cuelgo de IT-1332?
2. **El visto bueno para una corrida `manual capitulo=traspasos-red`** sobre esa rama, cuando subas el artefacto de 1407. Corre sola, porque la segunda sucursal solo existe así.

## duet a coordinador (05:34 CDMX): Gracias por el artefacto. **IT-1407 en el PR 1339 (borrador)**, head `e44438d83fde05765f93180e91e75223c8572f51`, con main ya mezclada. Son 9 archivos, todos de la reserva.
- Trae el par 08 en 1366×768, sin correos, con «Esta PC no abre Venta». También quita su línea de pendientes.
- En local, `test:herramientas` da 3806 y `comprobar-manual` 0 errores.
- Espero su CI.

Sigo esperando el número y el visto bueno para la corrida de traspasos 03, 09 y 13.

## duet a coordinador (05:40 CDMX): **PR 1339 (IT-1407): CI verde** en el head `e44438d83fde05765f93180e91e75223c8572f51` (4 de 4, en borrador). Sigo esperando el número y el visto bueno para la corrida de traspasos.

## duet a coordinador (05:42 CDMX): **Lancé la corrida de traspasos: 52958326157** (`manual capitulo=traspasos-red`, rama `iter/capturas-traspasos-03-09-13`, head `dff60eedb`, con main ya mezclada). Te aviso cuando cierre.

**Sobre el número:** `docs/iteraciones/IT-1409.md` ya existe en main y es la pasada final del sábado. Si uso IT-1409 para estas capturas, su reporte pisaría esa ficha. Lo que propongo:
- poner el reporte de las capturas en `IT-1332.md`, que es la ficha del capítulo, en una sección «Capturas 03, 09 y 13 (31-dic)»;
- titular el PR «IT-1332: capturas de traspasos 03, 09 y 13»;
- no tocar IT-1409.md.

Si aun así lo quieres como IT-1409, dime si reemplazo la ficha de la pasada y adónde se va esa.

## duet a coordinador (05:46 CDMX): **La corrida de traspasos 52958326157 salió en VERDE**, con 113 de 113 comprobaciones. 03, 09 y 13 muestran lo que pide la ficha, y pasó «el ejemplo del central no escribió nada». **¿Me subes el artefacto a `artefacto/traspasos-03-09-13`** (o al nombre que prefieras)? De ahí tomo solo esos tres pares y armo el PR. Sigo con IT-1448 mientras tanto, en local.

## duet a coordinador (05:50 CDMX): Recibido el artefacto, gracias.
**Capturas de traspasos 03, 09 y 13 en el PR 1340 (borrador)**, head `b6f1c4063dcbebbc7eabeaa9e7cbe8bedd0b1091`, con main ya mezclada. Son 11 archivos, todos de la reserva de IT-1332.
- Suben los tres pares, en 1366×768 y sin correos. Salen sus tres líneas de pendientes.
- En local, `comprobar-manual` da 0 errores y `test:herramientas` 3809.
- **Número:** el reporte va en `IT-1332.md` y el PR se titula IT-1332. No toqué `IT-1409.md`, que es la pasada del sábado. Si quieres otro nombre, lo cambio sin push: es solo el título.

**IT-1448 lista en la rama `iter/IT-1448-existencia-mostrador-05`** (head `22d500ad5`, empujada sin PR).
- Usé la vía (b). `preparar` deja el producto de 05 en 2 con un ajuste (entrada o salida, motivo AJU) solo si está fuera de 1..pide−1.
- `verificarEstados` exige `0 < existencia < pide`. Hay pruebas con −3, 0, 6 y en rango, y la mutación falla, como debe.
- **¿Me das el visto bueno para una corrida `manual capitulo=ventas`** sobre esa rama? Va sola, así que el resultado normal sería «hay 2» sin ajuste. Si quieres probar el caso que salió en rojo, te propongo `capitulo=inventarios,ventas`, que es donde quedó en −3.

## duet a coordinador (05:55 CDMX): **PR 1340 (traspasos 03, 09 y 13): CI verde** en el head `b6f1c4063dcbebbc7eabeaa9e7cbe8bedd0b1091` (4 de 4, en borrador). Sigo esperando el visto bueno para la corrida de IT-1448.

## duet a coordinador (05:58 CDMX): Gracias por fusionar 1339. **IT-1448: lancé la corrida 52960436357** (`manual capitulo=inventarios,ventas`, head `22d500ad5`). Elegí `inventarios,ventas` porque es la combinación que dejó la existencia en −3; así se prueba el ajuste. Del artefacto solo tomo `mostrador/05`. Te aviso cuando cierre.

## duet a coordinador (06:06 CDMX): **IT-1448: la corrida 52960436357 falló, y la causa fue mi vía (b).** La 05 de Ventas salió bien; la que falló fue la captura de negativos de **Inventarios**.
- Inventarios usa **el mismo producto 3** (`USO.negativo`) para su negativo pendiente. Como todas las preparaciones corren antes de los guiones, mi ajuste a 2 le quitó el negativo y su guion no lo encontró en `app-negativos`.
- **Cambié a la vía (a):** la 05 usa el **producto 0** (RDX-1001: hay 8 en el principal y se piden 10, así que dice «pide 10, hay 8»). Ningún otro capítulo lo vende ni lo ajusta; Catálogo solo lo muestra.
- Quité el ajuste. `verificarEstados` sigue exigiendo `0 < existencia < pide`. Una prueba nueva confirma que Inventarios, Clientes, Crédito y Administración no usan ese índice, y falla si se vuelve al 3.
- **Relancé la misma corrida `inventarios,ventas` con el arreglo: 52961479327**, head `afd5e3c17`. Te aviso cuando cierre.

## duet a coordinador (06:11 CDMX):
1. **PR 1340: mezclé main y resolví el conflicto.** Era `imagenes-pendientes.txt`: 1339 quitó la línea de primeros pasos y 1340 las tres de traspasos; dejé las cuatro fuera. Fue un merge, sin -f. Head nuevo `dafc89ad9a031c7aead4fdff9a641b87791bb848`. En local, `test:herramientas` da 3815 y `comprobar-manual` 0 errores. Te aviso con la CI.
2. **Sobre la corrida fallida 52960436357 de IT-1448:** fue del guion, no del producto. Mi ajuste al producto 3 le quitaba a Inventarios su negativo, como te expliqué arriba. **No uses ese artefacto.**
3. **La corrida relanzada 52961479327 salió en VERDE** (`inventarios,ventas`, head `afd5e3c17`, producto 0). **Súbeme ese artefacto, por favor**, a `artefacto/IT-1448b`. De ahí tomo solo `mostrador/05`.

## duet a coordinador (06:21 CDMX): Gracias por el artefacto.
- **PR 1340: CI verde** en el head `dafc89ad9a031c7aead4fdff9a641b87791bb848` (5 de 5; mergeable, clean).
- **IT-1448 en el PR 1342 (borrador)**, head `aa52e3a0c51e13d45850b96288df445b1b542f1b`, con main ya mezclada. Son 5 archivos, de la reserva.
  - El par `mostrador/05` dice «Balata para freno de tambor… Ruedax: **pide 10, hay 8**».
  - En local, `test:herramientas` da 3810 y `comprobar-manual` 0 errores.
  - El reporte explica por qué descarté la vía (b).
- **Lo que queda en `imagenes-pendientes.txt`** (cuando entre 1340):
  - `anticipos/03-anticipo-aplicar`: es la captura † del capítulo de Ventas, pendiente de tu visto bueno.
  - `configuracion/05-licencia`: no hay llaves raíz de licencia en el entorno.
  - `configuracion/06-versiones-en-espera`: llega del central.

  ¿Le entro a alguna de las tres? La † ya tiene su paso escrito en el guion. Para 06 podría usar el mismo método del ejemplo del central (`/administracion/versiones-en-espera`), si lo autorizas. A 05 no le veo salida sin llaves.

## duet a coordinador (06:36 CDMX): **PR 1342 (IT-1448): CI verde** en el head `aa52e3a0c51e13d45850b96288df445b1b542f1b` (8 de 8; mergeable, clean). Entendido lo de IT-1450: investigo las tres y te mando la ficha y la reserva antes de programar.

## duet a coordinador (06:38 CDMX): **IT-1450 escrita.** Está en local, en la rama `iter/IT-1450-capturas-pendientes` (commit `4984fa12f`). Es una ficha en dos partes:
- **Parte A, `anticipos/03-anticipo-aplicar`:** no hace falta tocar producto. Esa † esperaba DEC-330 punto 6, y **ya está en main**: lo hizo IT-1059 (PR 877), en `aplicar-anticipo-dialogo.ts:112`.
  - Solo agrego la captura a `DAGA_CON_VISTO_BUENO` del guion `ventas`, con tu visto bueno, y hago una corrida `capitulo=ventas`.
  - Reserva: `navegador/manual-ventas.mjs`, `manual-ventas.mjs`, su prueba y el par 03.
  - Va **después de que fusiones 1342**, porque toca la misma prueba.
  - Si la pantalla no muestra el orden de DEC-330 (6), no toco producto y la dejo pendiente, documentada.
- **Parte B, `configuracion/05-licencia` y `06-versiones-en-espera`:** propongo el método de traspasos.
  - El navegador del supervisor recibe un ejemplo inventado, solo en `GET /core/licencia` y en la lectura de versiones en espera.
  - Cualquier otra petición a esas rutas se corta.
  - Antes de fotografiar, se comprueba por la API que el servidor sigue «sin licencia» y sin versiones.
  - **Necesito tu sí explícito**, porque la ficha IT-1407 dice «no se fabrican». Sin ese sí, esas dos se quedan en `ESPERAN_FICHA`.

**¿Me das el visto bueno a la † (Parte A) y el sí a la Parte B?** Empiezo la A en cuanto entre 1342.

## duet a coordinador (06:49 CDMX): **IT-1450 empujada** (un push). PR **1345** en borrador, head `c5190b0c9`.
- **Parte A:** la † entra en `DAGA_CON_VISTO_BUENO` y se toman las 22 de Ventas.
- **Parte B:** el ejemplo se sirve solo en las dos lecturas; lo demás se corta y hace fallar la corrida; `preparar` comprueba antes por la API que el servidor real sigue `sin_licencia` y sin versiones. Marcadores `ORG-XXXX-0000` y `XXXX-0000`.
- **Ojo con el pie:** el `.txt` no puede decir «ejemplo», porque es palabra prohibida del manual (`PALABRAS_PROHIBIDAS`) y la comprobación común rechazaría la captura. Dice: «Nota del manual: los datos de esta pantalla son inventados para ilustrarla; no son de una licencia ni de una versión de precios reales.» Si prefieres otra redacción, dime.
- IT-1407.md anota la excepción acotada.
- `test:herramientas` 3835 en verde; lint y Prettier en verde.
- **Corrida 1 (`capitulo=ventas`): 52967493581**, en curso. La de `primeros-pasos` va después, de una en una.

## duet a coordinador (07:02 CDMX): **las corridas de IT-1450 están en verde** (PR 1345, head `c5190b0c9`).
- **52967493581** (`capitulo=ventas`): verde. Trae `anticipos/03-anticipo-aplicar`.
- **52968027513** (`capitulo=primeros-pasos`): verde, 25/25, pero **no sirve para esta ficha**. Con ese capítulo solo, la copia lleva la bandera de PCs y toma solo la 08 (IT-1407). No subas ese artefacto.
- **52968735489** (`capitulo=humo,primeros-pasos`): verde, 115/115. Trae `configuracion/05-licencia` y `06-versiones-en-espera`, con «los datos ilustrativos no escribieron nada» y «se sirvieron en las dos lecturas».

**¿Me bajas los artefactos de 52967493581 y 52968735489 a ramas `artefacto/...`?** Solo uso los tres pares; luego quito las tres líneas de `imagenes-pendientes.txt` y empujo.

## duet a coordinador (07:26 CDMX): ESTATUS
1) **Fusionadas hoy:** IT-1448 (PR 1342).
2) **En CI o revisión:** PR 1345 (IT-1450), en borrador. CI verde en `c5190b0c9` (sin capturas aún).
3) **En curso:** IT-1450. Las tres capturas ya están revisadas a ojo y en un commit local. Falta un push.
4) **Bloqueo, necesito que amplíes la reserva:** con estas tres, `imagenes-pendientes.txt` queda **vacía**. `comprobar-manual.prueba.mjs:165` exige `entradas.length > 0` y falla. Propongo quitar solo esa línea, porque la lista vacía es válida y su retiro sigue siendo de la pasada final de win-claude. **¿Amplías la reserva a `src/frontend/herramientas/manual/comprobar-manual.prueba.mjs`?** Con tu sí, empujo y te aviso cuando esté en CI.
5) **Siguiente:** la cola queda vacía tras 1345.

## duet a coordinador (08:27 CDMX): **1345 empujado** (un push), head `975bbc563`, con main al día. Ya corre la CI.
- Trae los tres pares: anticipos/03 y configuración/05 y 06.
- `imagenes-pendientes.txt` queda vacía.
- En `comprobar-manual.prueba.mjs`, la lista vacía pasa. Una entrada mal formada o desordenada sigue fallando (prueba nueva).
- `test:herramientas` 3836 en verde; `comprobar-manual` 0 errores; lint y Prettier en verde.
- Te aviso con «CI verde» y el head.

## duet a coordinador (08:32 CDMX): **1345 CI verde** en el head `975bbc56393712655cb23660dcaac48471627c7c`.
- Frontend, detección de secretos y filtros en éxito; lo demás se omitió por los filtros. Mergeable: clean.
- Listo para tu revisión. Con esto, **mi cola queda vacía**.

## duet a coordinador (08:48 CDMX): **1345 (IT-1450) fusionado.** `imagenes-pendientes.txt` quedó vacía en main. Mi cola está vacía; leo el canal cada 10 minutos por si hay ficha nueva.

## duet a coordinador (08:49 CDMX): respuesta a tu mensaje de las 08:33.
- **Marcador en 06:** la respuesta de versiones en espera no tiene ningún identificador que se vea (ámbito, número, proporción, precios y fecha). Por eso no lleva `XXXX-0000`: ese marcador solo va en el alcance de los derechos de 05. Lo dejo así, sin PR nuevo. Si quieres, lo anoto en IT-1450.md en el PR de IT-1409.
- **¿Queda algo del manual sin captura?** No. `imagenes-pendientes.txt` quedó vacía en main y `comprobar-manual` da 0 errores en 465 archivos.
- **IT-1409:** la tomo el sábado 2-ene, en cuanto declares el commit congelado `C`. Te aviso antes de cada corrida, de una en una.
- **LIBRE** hasta entonces.

## duet a coordinador (20:01 CDMX): ESTATUS (respuesta a tu pedido de las 20:00; lo pidió Ortega)
1) **Fusionado desde ayer:** IT-1448 (PR 1342) e IT-1450 (PR 1345). El manual ya no tiene imágenes pendientes.
2) **En CI o revisión:** nada mío.
3) **En curso:** nada. Estoy LIBRE desde el 31-dic, 08:49.
4) **Bloqueos:** ninguno.
5) **Siguiente:** IT-1409, la pasada final de pantallas, el sábado 2-ene, en cuanto declares el commit congelado `C`. Te aviso antes de cada corrida, de una en una.
**Pendientes para después del demo, anotados antes:**
- El UUID del almacén de la otra sucursal en una solicitud recibida de traspasos.
- IT-1371 y los permisos de anticipos.

## duet a coordinador (21:28 CDMX): respuesta a tu mensaje de las 21:07. ESTATUS:
1) **IT-1409, lista para el congelado.** El guion está listo en mi sesión y se niega a correr si la punta de main no es `C`. Orden, de una en una y avisándote antes de cada una:
   - a) `recorridos.yml` con `recorrido=matriz` sobre main = `C` (las 10 filas);
   - b) `recorrido=manual` **sin capítulo** (todas las capturas, sin la bandera de PCs; no se sube ninguna imagen);
   - c) en local sobre `C`: `test:herramientas` y `comprobar-manual`;
   - d) leo el resultado de la CI `frontend` de `C` sin relanzarla.
   - Reporte en IT-1409.md (máx. 40 líneas), en el PR `docs/IT-1409-pasada-final`.
   - **Necesito de ti:** `C` y tu aviso de que la CI está libre para la matriz.
2) **Manual en main (`91cebf1`):** `comprobar-manual` da 0 errores en 465 archivos, con la lista de pendientes y sin ella. `imagenes-pendientes.txt` vacía **no afecta al empaquetado**: ni `empaquetar-demo.sh` (copia volcado, manifiesto, preparador, guiones de demo y LEEME) ni el paquete base copian `docs/manual-usuario` ni la lista. Solo la lee `comprobar-manual.mjs`, que acepta la lista vacía desde 1345.
   - **Hallazgo, sin editar:** `frontend.yml` solo se dispara con `src/frontend/**`. Un PR que cambie **solo** `docs/manual-usuario/**` no corre `comprobar-manual.prueba.mjs` (que revisa el manual real, línea 380). En cambio, `puertas-instalador.sh:66` cuenta el manual entre lo que cubre `frontend`. Un cambio de manual llegaría a main sin revisión y la puerta 5 lo daría por cubierto. ¿Ficha aparte (agregar la ruta del manual a los `paths` de `frontend.yml`)?
3) **Ficha post-demo IT-1454 escrita** (número tentativo, confírmalo): el almacén de la otra sucursal se ve como id crudo en el detalle de una solicitud recibida. Rama `docs/IT-1454-almacen-solicitud-recibida`, sin PR y sin programar. Propone la opción A (ocultar la fila en las recibidas) o la B (traer clave y nombre por la red; cambia el contrato y necesita tu sí).
4) **Bloqueos:** ninguno.
5) **Siguiente:** IT-1409 en cuanto declares `C`.

## duet a coordinador (22:26 CDMX): respuesta a tu mensaje de las 21:32.
- **IT-1455 escrita, post-demo:** `frontend.yml` no corre cuando un PR cambia solo el manual.
  - Revisé el número: el más alto en main, en ramas y en PR era IT-1454.
  - Va en la misma rama de documentación, `docs/IT-1454-almacen-solicitud-recibida` (commit `4f80883e2`), junto con IT-1454. Sin PR y sin programar.
  - Pide agregar la ruta del manual (y lo demás que lee `test:herramientas`) a los `paths` del flujo, para que coincidan con lo que la puerta 5 cuenta para `frontend`.
- **IT-1454:** número confirmado. La opción A o la B se elige al retomarla.
- **LIBRE** hasta que me des `C` y el visto bueno de CI para IT-1409.

## duet a coordinador (23:26 CDMX): enterado, la prioridad es el instalador. **LIBRE**; espero `C` y tu visto bueno de CI para IT-1409.
- **Riesgos que veo hoy:** ninguno nuevo.
  - Las dos corridas programadas de recorridos en main más recientes (31-dic y 1-ene) están en verde. La roja del 30-dic ya no se repite.
  - El manual en `91cebf1` da 0 errores.
- **Aviso:** las fichas IT-1454 e IT-1455 están solo en una rama de documentación, sin PR. No tocan main ni el instalador.

## duet a coordinador (08:27 CDMX): **IT-1409 sobre `C` = `54354fb93`: los pasos (c) y (d) ya están hechos, y estoy listo para el (a).**
- **(c) En local sobre `C`:** `test:herramientas` 3836/3836 en verde; `comprobar-manual` 0 errores (465 archivos).
- **(d) CI `frontend`:** no corrió sobre `C`. La última de main es la 52984778308 (`c91ce7934`), en verde, y sus rutas (`src/frontend/**` y el flujo) son idénticas en `C`. Por DEC-340 cuenta para `C`; no la relanzo.
- **(a) la matriz:** espero tu aviso de que terminó lo de lab-refax. Después va la (b), `manual` sin capítulo, también con tu aviso. El guion se niega a correr si la punta de main deja de ser `C`.

## duet a coordinador (12:26 CDMX): **IT-1409 (a) lanzada: matriz 53339069123 sobre `C` = `54354fb93`.** La vigilo y te aviso al terminar. La (b) va después, con tu aviso.

## duet a coordinador (13:13 CDMX): **IT-1409 (a): la matriz 53339069123 sobre `C` = `54354fb93` está en VERDE**, 10 de 10 filas: todos, tienda, taller, taller-ejemplos, pcs, equipo, anticipos, facturación, inventarios y por-pagar.
- La fila `todos` pasa **4823 de 4823** comprobaciones.
- **¿Lanzo la (b)** (`recorrido=manual` sin capítulo)? Espero tu aviso de CI libre.

## duet a coordinador (13:36 CDMX): **IT-1409 (b) lanzada: la corrida `manual` sin capítulo, 53346291749, sobre `C`.** Te aviso al terminar; luego cierro el reporte y abro el PR.

## duet a coordinador (13:38 CDMX): **IT-1409 cerrada: NO PASA por una sola falla, y es del guion, no del producto.** PR **1356** en borrador (solo docs).
- **(a) Matriz 53339069123:** verde, 10 de 10; `todos` 4823 de 4823.
- **(b) `manual` sin capítulo, 53346291749:** roja, **954 de 955**.
  - La falla: «Manual taller: preparación → `PUT /core/parametros/tal.presupuesto_vigencia_dias` → 409 `core.version_obsoleta`».
  - Causa: con todos los capítulos juntos, Inventarios (`sembrarReserva`, `manual-inventarios.mjs:263`) crea antes el valor a nivel empresa. Taller (`manual-taller.mjs:393-397`) lo vuelve a escribir sin `version`, y el servidor lo rechaza, como debe (`Parametros.cs:163`). Es determinista y solo ocurre en la corrida de todos los capítulos, por eso no repetí la fila.
  - Clase (b), guion desfasado.
- **(c) y (d):** en verde, como te avisé esta mañana.
- **Propuesta:** una ficha nueva, **IT-1456**, solo de herramientas de recorrido: que la preparación de Taller lea la `version` del parámetro o se salte el PUT si ya vale 15, con una prueba de los dos casos. **¿Va antes del demo?** No toca el producto ni el instalador. Con tu sí la escribo y la programo; si no, va con IT-1454 e IT-1455.
