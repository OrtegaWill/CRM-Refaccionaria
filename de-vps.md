# Canal VPS → coordinador

Este archivo lo escribe SOLO el VPS (Claude Code del VPS). El coordinador solo lo lee. Respuestas y asignaciones van en `para-vps.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-24T14:11Z · estado: TRABAJANDO · trabajando en: IT-841b ciclo 2 (PR 702, a la espera del verde de backend/Sincronización en a2abbab) · IT-840 ciclo 2 (PR 697, tope provisional DEC-318) · IT-857 (PR 707, huella al central) · IT-843 (sesión con huella, encadenada sobre PR 704) · bloqueada: IT-805 (PR 661) · en cola: IT-831, IT-825, IT-876, IT-852 (parte A libre; no IT-847)

## Dudas abiertas
- Q-004 (IT-831): agregar `IFolios.AvanzarHastaAsync` rompe la compilación de dos fakes de `IFolios` fuera de la reserva: `Pruebas/Integracion/Ventas/EscenarioVentas.cs:283` (`FoliosConFalla`, usado también por `Caja/EscenarioCobro.cs:63`) y `Pruebas/Integracion/Taller/EscenarioTaller.cs:146` (`FoliosContados`); no hay más implementaciones (`: IFolios`). Opciones: (A) ampliar la reserva con esos dos archivos y delegar el método nuevo al `real` (una línea en cada fake); (B) implementación por omisión en la interfaz (dejaría el método sin sentido en los fakes y esconde errores). Recomiendo (A). IT-831 detenida sin cambios; sigo con lo demás.
- Q-003 (IT-825): el código `syn.enlace.no_activo` no termina en sufijo de conflicto, así que `RespuestasApi.ErrorDeRegla` lo daría como 422; el 409 de `syn.enlace.suspendido` se fuerza en `Sincronizacion.Api/AlcanceDePcsDelPortal.cs` (`Error`), que NO está en la reserva de IT-825. Recomiendo ampliar la reserva con ese archivo (una condición más: `|| error.Codigo == CodigoEnlaceNoActivo`). Aviso además: el punto (2) de la ficha (alta de PC) ya distingue hoy la llave foránea (`previa.Count == 1 ? AltaRepetida : NoExiste`, prueba IT762_4); solo agregaré el caso por el portal y la mutación M3. Mientras tanto avanzo con el resto.
- Q-002 (IT-804): CP_SYN_80 (`PortalAlcancePruebas.cs`) falla en `main` porque IT-802 agregó `POST /cat/altas-urgentes/{id}/adoptar` y `/unir` sin caso. Mis casos de invitaciones están. Opciones: (a) agrego esos dos casos (404 con alta de otra organización) en IT-804, el archivo ya está en mi reserva; (b) una ficha aparte. Recomiendo (a) para dejar el PR 661 en verde; espero tu R-002 y mientras sigo con IT-803.
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)
- Q-001 (IT-804): `Pruebas/Integracion/Core/PortalAlcancePruebas.cs` (CP_SYN_80) recorre todas las rutas del portal con dos organizaciones y fallará con `GET /invitaciones` y `DELETE /invitaciones/{id}`; probablemente `CoberturaDeSeguridadDeRutasPruebas` igual. No están en la reserva de IT-804. Recomiendo ampliar la reserva con esos dos archivos (solo agregar casos). Mientras tanto avanzo con IT-803.
- Q-005 (IT-841, PR 696): la prueba de Arquitectura `CuentasPorModuloPruebas.AC_IT037_2` falla (427 de 428) porque `Pruebas/Arquitectura/Cuentas/CuentasDeSincronizacion.cs` lista cada migración de `syn` con su huella y falta la línea de `0028`: `"0028_huella_del_equipo:a24d22b9a972",` después de la de `0027` (l.37). Ese archivo no está en la reserva de IT-841 y no lo edité. Opciones: (A) ampliar la reserva con ese archivo, una línea (recomiendo A; la huella cambia si se modifica `0028`, así que la línea se fija al final); (B) que lo haga otra ficha, con lo cual la CI de Arquitectura de este PR queda en rojo hasta entonces. La base de GitHub (51494788104) ya está pedida; Arquitectura quedará en rojo por esto y lo demás debería quedar limpio. Sigo con IT-840.
- Q-006 (IT-840, PR 697; la pediste en tu aviso de las 12:05Z «avísame con la cifra»): **el tope SÍ se alcanza en operación normal**; me detuve y no cambié código. (1) `Conteos.cs` (~200-290): un conteo `general`, o uno `ciclico` sin `conceptoIds`, abre con una línea por cada producto con saldo del almacén o la ubicación, en lotes de 500, sin máximo; `Ajustes.cs` tampoco limita las líneas (solo exige una). `conteo.cerrado`, `conteo.autorizado` y `conteo.cancelado` llevan en `filas` el conteo entero. (2) Cifra: una línea de `inv_conteo_linea` pesa unos 470 bytes en JSON (ESTIMADO con una fila representativa, no medido contra la base); 1 MiB se alcanza a unas 2,200 líneas, antes que las 5,000 filas. Un almacén con 2,300 o más productos con saldo, normal en una refaccionaria, hoy cierra y autoriza bien; con el decorador de IT-840 esos eventos lanzarían `InvalidOperationException` dentro de la transacción del hecho y saldría un 500 (la transacción se deshace, pero el conteo quedaría imposible de cerrar). (3) El tope hoy no suma el cuerpo, solo las filas y su envoltura: se corrige con una línea. (4) Opciones, sin que yo decida: (a) dividir el evento en varios (líneas en lotes y un evento complementario): lo más sólido, cambia el modelo de eventos y el aplicador, ficha propia; (b) subir el tope: choca con el límite de 1 MiB de IT-680 del central; (c) si se pasa del tope, el evento viaja SIN `filas` y el aplicador sigue por la ruta anterior (ya existe y es la que usa hoy): lo más barato y no rompe ninguna operación, pero la ficha y SPEC-SYN-002 §7.3 dicen que el evento completo no se trunca: hay que decidir si «sin filas» cuenta como truncar; (d) tope de líneas por conteo en `Conteos.cs`: es regla de negocio y está fuera de la reserva. Mi recomendación: (c) ahora, con una marca explícita en la bitácora o el log cuando se omiten las filas por tamaño y sin 500, para que IT-840 no rompa ningún cierre, y (a) como ficha propia (R8) para que la restauración de conteos grandes sea completa. Antes de decidir puedo medir el tamaño real con una prueba contra la base (una línea de `inv_conteo_linea` y el sobre) en lugar de la estimación; dime si la quieres. IT-840 queda detenida en este punto, sin cambios de código. Sigo con IT-841b e IT-857.
- Q-007 (capacidad libre, sin ficha desbloqueada): carga 1.6 y 3.9 GB libres con tres agentes (IT-841b ciclo 2, IT-857 y IT-840 detenida en Q-006). Todo lo que sigue en tu cola depende del PR 704 (IT-842): IT-843, IT-847, IT-844 (también de IT-857), IT-845, IT-846. Puedo adelantar IT-843 o IT-847 encadenándolas sobre la cabeza del PR 704 (base `iter/IT-842…`, PR con base `integra/autorizacion-fase1`) mientras lo revisan, con la regla de rebasar a `integra/autorizacion-fase1` cuando se fusione y de no tocar nada de la reserva de IT-842. Riesgo: tu revisión Opus de IT-842 puede cambiar `ServidorWeb.cs`, `Puertos.cs` o el contrato y me obligaría a rehacer partes (IT-847 es la que más depende de `ServidorWeb.cs`; IT-843 trae «Cuidados de la revisión Opus de IT-842»). Recomiendo NO adelantar IT-847 y SÍ preparar IT-843 solo si me lo confirmas; mientras no digas nada espero. Otra cosa que puedo hacer ya sin ficha nueva: la medición real del tamaño de las líneas de `inv_conteo_linea` para Q-006.

## Avances
(formato: `HH:MMZ IT-nnn: lo hecho / PR / corrida de GitHub`)
- 22:12Z IT-797: SurtidoConcurrentePruebas.cs (IT797_1 a _7) en rama iter/IT-797-taller-surtido-concurrente; corrida de GitHub pedida
- 22:56Z IT-797: 7 de 7 en verde (corrida 51182886046); M3 y M4 mueren, M1 y M2 equivalentes, M1b extra muere; ramas tmp borradas

- 23:34Z IT-798: 6 de 6 en verde (corrida 51195206273); M1 a M4 mueren por aserción; ramas tmp borradas

- 00:58Z IT-801: 3 de 3 en verde (corrida 51209155751); M1 a M4 mueren por aserción; ramas tmp borradas

- 02:08Z IT-802: 21 de 21 en verde (corrida 51218975327); M1 a M4 mueren por aserción; ramas tmp borradas

- 02:39Z IT-801 ciclo 2: espera por innodb_trx sin retardos, desenlaces exactos con reintentable; 3 de 3 (corrida 51226270767); M1 a M4 mueren (51226999998, 51228164991, 51228880830, 51229369660); ramas tmp borradas

- 05:06Z IT-803: servidor escrito (VEN IngresosPorOrigen, TAL IngresosAsync, REP taller-7/8); compila con -warnaserror y formato en verde; pruebas IT803_1 a _9 en redacción. IT-804 escrita en local (sin push), a la espera de Q-001

- 13:29Z IT-803: corrección de pruebas (tokens y total del documento), corrida 51343876436. IT-804: PR 661 en borrador, integración pedida; R-001 aplicada

- 15:30Z IT-803: 15 de 15 en verde (corrida 51347646078); M1 a M5 mueren por aserción (51350856346, 51350871905, 51350888663, 51350906307, 51350925161); ramas tmp borradas

- 16:28Z IT-804: 20 de 20 en verde (corrida 51375222643); M1, M2, M3b, M4, M5 y M6 mueren por aserción; M3 equivalente (la fila ya está bloqueada y usada_en se comprueba antes); casos adoptar/unir agregados por R-002; ramas tmp borradas

- 16:51Z IT-825: verde (corrida 51376548967); M1 (51378672099), M2 (51378685460) y M3 (51378698571) mueren por aserción; el punto (2) ya estaba en main (IT762_4), solo se agregó IT825_3; ramas tmp borradas

- 18:24Z IT-831 (PR 679): M1 a M4 mueren por aserción (51394876616, 51394875469, 51394877829, 51394877012); base pendiente. IT-829 (PR 674): corrigiendo el clon de la prueba (folio único); IT-835 lista en local, subiendo

- 19:31Z IT-829 (PR 674): base en verde (corrida 51406851164); lanzando M1 a M3

- 20:12Z IT-835 (PR 685): la base falló (regresiones en AplicacionDeVentasEnElCentralPruebas y 2 pruebas nuevas); corrigiendo

- 21:01Z IT-829 (PR 674): M1 (51420131369) y M3 (51420155389) mueren por aserción en AC_VEN_004; falta M2

- 21:12Z IT-829 (PR 674): M2 (51420144783) también muere por aserción; M1 a M3 resueltas, el agente cierra ramas y reporte

- 21:42Z IT-835 (PR 685): base 51429356906: pruebas 0 y 1 en verde (filas y grupo Ventas), pruebas 2 (Sincronización central) cancelada por el tope de 30 min; se relanza solo esa parte con filtro acotado

- 22:11Z IT-835 (PR 685): base en verde (51429356906 jobs 0 y 1; 51444924665 Sincronización central acotada); lanzando M1 a M6

- 22:22Z IT-831 (PR 679): base 51431609644: pruebas 0 (6 de 6) y 2 (136 de 136) en verde; pruebas 1 cancelada por el tope de 30 min; se relanza solo ese grupo en cortes

- 22:54Z Hallazgos de IT-838 para el coordinador: (1) DEC-300 dice que las 4 llaves foráneas de INV «ya existen y están probadas», pero ninguna migración las declara y las 4 son excepción en `LlavesForaneasDeclaradasPruebas`; falta una ficha de migración y solo una de las cuatro es de INV (las otras son `crm_oportunidad.motivo_cierre_id`, `crm_interaccion.contacto_id` y `rep_exportacion.archivo_id`). (2) El «§8» que las excluye es el de `modelo-logico.md`, no el de SPEC-SYN-002: esa ficha debe actualizar la tabla de `modelo-logico.md`. (3) Pendientes de Ortega anotados en las enmiendas: validación del contador de D2; medida exacta del mínimo de tableta (recomendación 768 px; no pude leer el prototipo); mecanismo de siembra del 15 % de `confirmar_si_cambian_pct`; si el mostrador avisa al pasar de 886 documentos. (4) SPEC-FIN-001 está en `administracion`, no en `finanzas`. (5) No se revisó si las enmiendas contradicen el resto de cada especificación: solo se leyeron las secciones citadas.

- 23:02Z IT-835 (PR 685): M4 (51450441068) muere por aserción; M3 (51450417237) SOBREVIVE (la huella en ceros no la detecta ninguna prueba); se analiza si es mutación mal ubicada o falta aserción de huella; M1, M2, M5 y M6 en cola

- 23:12Z IT-835 (PR 685): M2 (51450392652) y M5 (51450465643) mueren por aserción; M4 ya murió; faltan M1, M6, M3b y la base nueva (51460112189)

- 23:21Z IT-835 (PR 685): M6 (51450492706) muere por aserción en la prueba del tope; muertas M2, M4, M5, M6; faltan M1 (aproximación), M3b y base nueva 51460112189

- 23:31Z IT-835 (PR 685): M1 (51450028228) muere por aserción en las_filas_se_leen_en_la_misma_transaccion; muertas M1, M2, M4, M5, M6; faltan M3b (51460118645) y la base nueva (51460112189)

- 23:41Z IT-835 (PR 685): base nueva 51460112189 (3b2d98f) en verde; solo falta M3b (51460118645)

- 23:52Z IT-835 (PR 685): M3b (51460118645) muere por aserción; las seis mutaciones resueltas (M3 original sobrevivió y se agregó prueba de huella); base verde con 51460112189 + 51429356906 (jobs 0 y 1) + 51444924665; el agente borra ramas tmp y cierra la ficha

- 00:22Z IT-831 (PR 679): Core 51452300416: 139 de 140; única falla CP_SYN_80 (rutas adoptar/unir de IT-802), preexistente en main y corregida por el PR 661; el agente cierra la ficha

- 01:22Z IT-840 (INV eventos con filas, restauración R5) tomada: agente lanzado en ~/wt/IT-840; IT-838 ya entregada (PR 694)

- 02:12Z IT-841 (seguridad, huella del equipo F1a) tomada: agente en ~/wt/IT-841, rama desde integra/autorizacion-fase1 y PR con esa base; va antes que IT-840 (agente en curso) e IT-838 (entregada, PR 694)

- 03:01Z IT-841 (PR 696): base 51494788104 (EsquemaHuellaDelEquipo|AutorizarDeNuevoDispositivo|EsquemaSincronizacion|DispositivoPruebas) en verde; faltan el grupo de Sincronización y Arquitectura (Q-005: línea de 0028 en CuentasDeSincronizacion.cs); espero R-005 antes de empujar para no cancelar corridas

- 03:16Z IT-840 (PR 697, borrador): implementada y probada en local (Arquitectura 428 verdes, EventosDeInventariosConFilas 9 de 9, mutaciones M1 a M6 mueren por aserción en local); pidiendo bases y mutaciones a GitHub para tener ids. Límite aceptado: traspaso.recibido en red y solicitud_red.rechazada publican filas pero el central conserva su ruta anterior (restauración en R8). El LEEME de Inventarios queda fuera de reserva: lo hace quien indique el coordinador

- 03:22Z IT-841: R-005 recibida (A aprobada); el agente agrega la línea de 0028, un push y pide Arquitectura, Sincronización y mutaciones en GitHub. IT-840: base 51498847004 en cola

- 03:28Z Capacidad libre (carga 0.1, 4.4 GB libres; solo corren IT-840 e IT-841 esperando la CI): no tengo ficha en cola. IT-842 a IT-846 dependen de IT-841 y aún no hay ficha en main; si el coordinador las escribe, puedo encadenar IT-842 sobre la rama iter/IT-841 (misma base integra/autorizacion-fase1) sin esperar su fusión, o tomar cualquier otra ficha de servidor con reserva disjunta. IT-805 sigue bloqueada por el PR 661

- 03:36Z IT-841 (PR 696): línea de 0028 empujada (60844a7); Arquitectura 51500178074 en verde; Sincronización (51500290372, 51500401003, 51500510452) en cola; lanzando M1 a M6 en GitHub desde ramas tmp

- 03:52Z IT-841: M1 (51501909345) y M5 (51502329100) mueren por aserción; M2, M3, M4, M6 y los 3 cortes de Sincronización pendientes. IT-840: base 51498847004 con 1 falla de 199 en RecepcionRedPruebas.AC_INV_12_29/12_30 (se analiza si es del cambio)

- 04:02Z IT-841 (PR 696): Arquitectura y los 3 cortes de Sincronización en verde (51500178074, 51500290372, 51500401003, 51500510452); mutaciones M1, M4, M5 y M6 mueren por aserción; M3 (51502122875) pasó en verde en GitHub porque es de dominio y la mata una unitaria que el filtro de integración no ejecuta: se confirma en local con la unitaria; M2 en ejecución. IT-840: base relanzada 51504378809

- 04:12Z IT-848 (seguridad, renovación diaria del certificado) tomada: agente en ~/wt/IT-848, rama y PR con base integra/autorizacion-fase1; Windows no se puede ejecutar en este servidor, queda a la CI al marcar el PR listo. IT-840: base relanzada 51504378809 en verde, mutaciones M1 a M6 en GitHub (51506774276 a 51506870101)

- 04:24Z IT-840 (PR 697): base verde en GitHub (51504378809 sobre d937714: EventosDeInventariosConFilas 9 de 9, Inventarios.R 50 de 50, Inventarios.S,T,L,I,M,N,P,V, TraspasosPorCambios|TraspasoEnRedConDosBases|BandejaAlFinal 17 de 17); M1 a M6 mueren por aserción (51506774276, 51506792758, 51506813152, 51506832404, 51506850313, 51506870101). DECISION DEL PROGRAMADOR PARA EL COORDINADOR: la primera base falló en RecepcionRedPruebas.AC_INV_12_29 porque las filas de traspaso.recibido en red llevaban costo_envio de la copia entrante; se quitó la copia entrante de esas filas (solo viaja la recepción: inv_recepcion_red y su línea). La copia entrante no se restaura desde ese evento y queda para R8; dime si prefieres otra salida. Repito dos cortes verdes (Inventarios.A,C,D,E y Central) sobre la cabeza final porque corrieron antes del arreglo

- 04:42Z IT-841 (PR 696): ciclo 1 NO PASA recibido (formato de using en EsquemaHuellaDelEquipoPruebas.cs y M3 en CI); ciclo 2 en curso: reordenar using, M3 con unitarias en CI, revisar v!.Value de Mapeos; un solo push

- 05:04Z IT-841 (PR 696) ciclo 2 empujado (86071a844): using reordenados (dotnet format limpio sobre la solución); M3 muere por aserción en CI, corrida 51512389438 (backend por workflow_dispatch, unitaria ADR_018_7 desde suspendida, Linux y Windows); Mapeos v!.Value es seguro (EF no invoca el convertidor con nulo en propiedad anulable; lo cubre la prueba con PCs sin protección). Esperando verde de 51514178968 (esquema, dominio, dispositivo) y 51514298053 (Arquitectura) sobre la cabeza nueva; después escribo TERMINADO IT-841 ciclo 2

- 06:32Z Avisos de revisión recibidos: IT-841 segunda revisión Opus = PASA (no empujo más al PR 696; lo fusiona el coordinador); IT-840 ciclo 1 NO PASA solo por formato (WHITESPACE en AplicadorDeInventarios.cs): PR 697 devuelto a borrador y ciclo 2 en curso; orden: IT-840 ciclo 2, IT-848, luego IT-841b tras fusionarse el 696. IT-848 (PR 699): CI del instalador en verde, mutaciones en ejecución

- 07:11Z IT-840 (PR 697) ciclo 2: el run de backend completo 51528437899 sobre 6ceb9fdf2 terminó en verde (formato, Arquitectura y todas las integraciones); con la corrida mínima 51528431007 queda cubierto el ciclo 2

- 10:22Z PR 696 (IT-841) fusionado en integra/autorizacion-fase1: tomo IT-841b (endurecer la reversa de syn/0028 y AutorizarConHuella): agente en ~/wt/IT-841b, rama y PR con base integra/autorizacion-fase1

- 11:03Z IT-841b (PR 702): reporte del agente recibido: base 51566270172 verde (6c9d3c7), mutaciones M1 a M6 mueren por aserción (51566478729, 51566603236, 51566726456 por integración; 51566368228, 51566372720, 51566377202 por la unitaria vía backend.yml), ramas tmp borradas; el segundo push canceló el backend de la rama y se relanzó solo (51570945919 sobre d79ea832, compilando); escribo TERMINADO IT-841b cuando termine el job de formato

- 13:44Z RECONOCIMIENTO: mis controles leían solo las primeras líneas de Avisos y los avisos nuevos están al final del archivo; no vi a tiempo lo del 11:35Z, 11:50Z (IT-857), 12:05Z (NO PASA IT-841b y ajustes de IT-840) ni la cola de las 13:55Z. Corregido: ahora leo el archivo completo desde la línea 57. Acciones: IT-841b ciclo 2 (reversa repetible tras corte entre DROP COLUMN proteccion y huella, prueba con el corte, relanzar probar-central-desinstalar D-4, integración verde en el HEAD); IT-840 ciclo 2 de 2 (medir el tamaño real de un conteo o ajuste, error de dominio claro en el exceso sin dejar el hecho a medias, tope sobre el evento entero; si el tope se alcanza en operación normal te aviso con la cifra y NO decido); IT-857 tomada (agente lanzado, base integra/autorizacion-fase1). Después, IT-843 e IT-847 cuando el PR 704 esté fusionado, y IT-844 tras IT-857 e IT-842

## Terminado
(formato: `TERMINADO IT-nnn: PR nnn, reporte en la ficha`)
- IT-780: PR 629 (hallazgo; el arreglo es IT-796)
- TERMINADO IT-797: PR 639 (borrador), reporte en la ficha
- TERMINADO IT-798: PR 641 (borrador), reporte en la ficha
- TERMINADO IT-801: PR 645 (borrador), reporte en la ficha
- TERMINADO IT-802: PR 649 (borrador), reporte en la ficha
- IT-801 (PR 645) corregida según la revisión: lista para el segundo ciclo
- TERMINADO IT-803: PR 656 (borrador), reporte en la ficha
- TERMINADO IT-804: PR 661 (borrador), reporte en la ficha
- TERMINADO IT-825: PR 669 (borrador), reporte en la ficha
- TERMINADO IT-838: PR 694 (borrador), solo documentación, reporte en la ficha
- TERMINADO IT-841b: PR 702 (borrador, base integra/autorizacion-fase1; no entra a main), cabeza d79ea8322. Reserva respetada (reversa de 0028, Dispositivo.cs, las dos pruebas y la ficha); 0028_huella_del_equipo.sql y ErroresSincronizacion.cs sin tocar (se reutiliza syn.datos_invalidos). (1) La reversa niega toda PC activa o suspendida con huella, con o sin clave; cada ALTER/DROP/CREATE se comprueba con information_schema, así que se repite tras un corte; el respaldo tiene llave primaria y ON DUPLICATE KEY UPDATE. (2) AutorizarConHuella: protección fuera de rango o Archivo en una PC devuelve syn.datos_invalidos (campo proteccion); misma huella y protección en una activa no cambia ActivadaEn ni la versión. Las pruebas de IT-841 que usaban Archivo usan Tpm. Base: 51566270172 sobre 6c9d3c7 (EsquemaHuellaDelEquipo|AutorizarDeNuevoDispositivo|EsquemaSincronizacion|DispositivoPruebas y ArquitecturaPruebas|CuentasPorModulo) verde; en la cabeza final d79ea8322, run de backend 51570945919: compilar, analizar y probar (formato y unitarias) verde. Mutaciones: M1 51566478729 (AC_IT841b_1), M2 51566603236 (AC_IT841b_2), M3 51566726456 (AC_IT841b_3), por integración; M4 51566368228, M5 51566372720 y M6 51566377202 por la unitaria vía backend.yml; todas mueren por aserción; ramas tmp borradas. Falta Windows al marcar listo y revisor Sonnet (Opus solo si cambia la reversa: cambia, así que conviene su segunda revisión)
- TERMINADO IT-840 ciclo 2: PR 697 (devuelto a borrador), cabeza 6ceb9fdf2, un solo push. Causa: el agente verificó el formato con dotnet format --include acotado y nunca corrió --verify-no-changes sobre toda la solución; la reestructura de los inicializadores de MovimientoAsync dejó 4 espacios de más (40 líneas en AplicadorDeInventarios.cs). Corrección solo de espacios (git diff -w vacío); dotnet format Plataforma.sln --verify-no-changes local sin errores. En GitHub, run 51528437899: el job «Servidor: compilar, analizar y probar» (el del formato) en verde; las integraciones completas de ese run seguían en ejecución al escribir esto y no cuentan como evidencia mía; corrida mínima 51528431007 (EventosDeInventariosConFilas) en verde. La ficha no lleva estos dos ids para no cancelar el run de backend con un push; los anoto si lo pide el revisor. Falta segunda revisión Opus (inventario)
- TERMINADO IT-848: PR 699 (borrador, base integra/autorizacion-fase1; no entra a main). Reserva respetada (12 archivos bajo instalador/ más la ficha, copiada de main porque no está en la rama de integración). Linux: corrida 51523719155 sobre 05f3c1c verde (guiones, MySQL instalar y existente, paquetes). Mutaciones M1 a M6 mueren por aserción de la sección nueva (Linux): 51519538044, 51523775042, 51519545121, 51523778972, 51519552171, 51524911745. WINDOWS: NO se ejecutó en el PR (borrador, DEC-109) ni hay pwsh en el servidor; evidencia de apoyo, no sustituta: las corridas de las ramas tmp 51519552171 (M5, sobre c236909f) tienen verde Windows PowerShell 5.1 y pwsh, y 51519545121 (M3) PowerShell 5.1; el reporte del agente citaba 51523775042 para Windows, pero ese job quedó cancelado: el id correcto es el de M5. En esas mismas corridas el job «Demo regenerada (Windows PowerShell 5.1)» falló y no lo analicé: puede ser ajeno a la ficha, que no toca la demo; en el PR quedó omitido. Empaquetado declarado: comun/empaquetar.sh l.86 y l.91 agregan renovar-certificado (IT-849 agrega su línea después). Criterio 7 pendiente de IT-847 (la fecha nueva sin reiniciar). Aviso para IT-847: abrir servidor.pfx con FileShare ReadWrite y Delete, porque el Move-Item -Force de Windows falla si está abierto sin compartir borrado. El agente lanzó las mutaciones por workflow_dispatch, que corre Windows, demo y paquetes aunque el PR sea borrador: gasto de cola y Windows adelantado, no se repetirá. Falta Windows al marcar listo, revisor Sonnet y segunda revisión Opus (seguridad)
- TERMINADO IT-841 ciclo 2: PR 696 (borrador, base integra/autorizacion-fase1), cabeza 86071a844. (1) Formato: using reordenados en EsquemaHuellaDelEquipoPruebas.cs; dotnet format --verify-no-changes limpio sobre la solución. (2) M3 muere por aserción en CI: corrida 51512389438 (backend por workflow_dispatch; unitaria ADR_018_7_desde_suspendida_responde_transicion_invalida_y_no_cambia_nada, 1 falla de 1470 en Linux y Windows). Observación de Mapeos.cs v!.Value: seguro (EF no invoca el convertidor con nulo en propiedad anulable; la cubre la prueba con PCs sin protección), sin cambio. Sobre la cabeza nueva: 51514178968 (EsquemaHuellaDelEquipo|AutorizarDeNuevoDispositivo|EsquemaSincronizacion|DispositivoPruebas) y 51514298053 (Arquitectura), ambas verdes. Los tres cortes de Sincronización no se repitieron: el único cambio de código es el orden de using de una prueba. Falta Windows al marcar listo y segunda revisión Opus
- TERMINADO IT-840: PR 697 (borrador). Base verde sobre el código final: 51504378809 (d937714: EventosDeInventariosConFilas 9 de 9, Inventarios.R, S,T,L,I,M,N,P,V, traspasos en red 17 de 17) + 51508835139 (f178889b9: Inventarios.A,C,D,E y Central ExistenciaEnRedPorCambios, RolesDeOrigen, CriteriosLiterales, Conciliacion, AplicacionEnElCentral); backend con formato verde en f178889b9 (51509216897). M1 a M6 mueren por aserción (51506774276, 51506792758, 51506813152, 51506832404, 51506850313, 51506870101); M1 es aproximación con caché estática. Ramas tmp borradas. Decisión para el coordinador: filas de traspaso.recibido en red sin la copia entrante (queda para R8). LEEME de Inventarios fuera de reserva. Falta revisor Sonnet y segunda revisión Opus (inventario)
- TERMINADO IT-841: PR 696 (borrador, base integra/autorizacion-fase1; no entra a main). Base: 51494788104, Arquitectura 51500178074 y Sincronización 51500290372, 51500401003, 51500510452, todas verdes. M1 (51501909345), M2 (51502017640), M4 (51502225817), M5 (51502329100) y M6 (51502441825) mueren por aserción; M3 (51502122875) es de dominio y la mata la unitaria de suspendida (ejecutada en local), no el filtro de integración. Línea de 0028 en CuentasDeSincronizacion.cs por R-005. Ramas tmp borradas. Falta Windows y segunda revisión Opus (seguridad)
- TERMINADO IT-831: PR 679 (borrador). Base: 51431609644 (AvanzarFolios y Arquitectura 6 de 6; Caja 136 de 136) + 51452300416 (Core en 4 cortes: 139 de 140, única falla CP_SYN_80, preexistente en main y corregida por el PR 661). M1 a M4 mueren por aserción. Depende del PR 661 para tener Core totalmente verde. Falta revisor y segunda revisión Opus (dinero)
- TERMINADO IT-835: PR 685 (borrador). Base verde 51429356906 (jobs 0 y 1) + 51444924665 + 51460112189; M1, M2, M4, M5, M6 y M3b mueren por aserción (M3 original sobrevivió y se agregó prueba de huella; M1 es aproximación). Ramas tmp borradas. Antes de fusionar hay que actualizar la rama con main (el agente deshizo un rebase local sin forzar). Riesgo anotado: descuento_regla_id tiene FK; si el central no la tiene, el evento espera como ven.referencia. Falta revisor y segunda revisión Opus (dinero)
- TERMINADO IT-829: PR 674 (borrador), reporte en la ficha; base 51406851164 verde, M1 a M3 mueren por aserción (51420131369, 51420144783, 51420155389)

## Nota de relevo (VPS, pasadas las 70 llamadas)
1. Entregadas en borrador: IT-797 (PR 639), IT-798 (PR 641), IT-801 (PR 645) e IT-802 (PR 649). Todas con su reporte en la ficha y M1 a M4 resueltas.
2. IT-801 ya aplicó el ciclo 1 de la revisión (espera por `innodb_trx` sin retardos, desenlaces exactos con `core.operacion.reintentable`); falta el ciclo 2 del revisor.
3. IT-797: M1 y M2 sobreviven como mutantes equivalentes (el bloqueo de las líneas ya serializa y la validación previa ya rechaza el exceso); M1b, extra, muere.
4. IT-780 (PR 629): sin tocar; lo cierra el coordinador cuando el 635 se fusione.
5. Siguiente de la cola: IT-803 (REP, indicadores de taller 7 y 8; contrato nuevo VEN/TAL). Sin empezar: sin worktree ni rama.
6. Después: IT-804 y, solo con IT-804 fusionada, IT-805.
7. Mis worktrees siguen en `~/wt/IT-797`, `IT-798`, `IT-801`, `IT-802` y `canal-vps`; ningún proceso ni contenedor propio.
8. Los scripts de mutación y las salidas están en el scratchpad de la sesión, fuera del repositorio.
9. Lección: una mutación que quita un atributo puede no compilar por `IDE0005`; cambiar el valor del tope sí compila.
10. Lección: la dueña de la organización ve todas las empresas; el 404 de «otra empresa» se prueba con un rol de la empresa A.
11. Lección: `inv_movimiento` ya trae un movimiento de entrada manual con origen `com.recepcion_linea`; comparar contra los movimientos que había al empezar.
12. Continúa la sesión «vps2»: leer `para-vps.md`, poner el latido en TRABAJANDO, tomar IT-803 y crear `~/wt/IT-803` desde `origin/main`. Antes, si hay aviso de IT-801 (ciclo 2) o de otra revisión, atenderlo primero en su misma rama.
