# Cotejo de CA-1 a CA-12 de SPEC-INS-002 contra las pruebas del central (IT-1137)

Acta de lectura (sin código ni corridas). Hecha por lab-refax el 2026-12-28 sobre `main`. Spec: `refaccionarias-platform/docs/08-specifications/administracion/SPEC-INS-002-instalador-central.md` §7. Rutas de pruebas relativas a `refaccionarias-platform/instalador/pruebas/` (`pr/`); servidor en `src/backend/Pruebas/Integracion/Sincronizacion/Central/`. «Latest» = `ubuntu-latest`; «22.04» = `ubuntu-22.04` (matriz de `.github/workflows/instalador-central.yml`, corre completa al marcar el PR listo, en push a `main`, a mano y a diario; en borrador solo corre el humo `probar-central-linux.sh` en latest, IT-886). Una mención en un comentario no cuenta; solo una aserción que falla el guion.

## 1. Matriz

| CA | Sub-afirmación | Aserción (`archivo:línea`, texto) | CI | Veredicto |
|---|---|---|---|---|
| 1 | La instalación nueva sale con 4 | `pr/probar-central-linux.sh:230` `[ "$RC" -ne 4 ] … falla "CA-1: … debía salir con 4"` | latest, 22.04; humo en borrador | Cubierto |
| 1 | Aviso del certificado de prueba | `:231` `grep -q 'Certificado de PRUEBA'` | ídem | Cubierto |
| 1 | `/api/v1/salud` 200 y `modo=central` | `:236` `falla "CA-1: /api/v1/salud debía dar 200 con modo=central"` | ídem | Cubierto |
| 1 | `/` y una ruta interna dan `index.html` | `:237` (`/`) y `:238` (`/una/ruta`) `falla "CA-1: … index.html"` | ídem | Cubierto |
| 1 | `/api/x` da 404 | `:239` `falla "CA-1: /api/x debía dar 404"` | ídem | Cubierto |
| 2 | Repetir la misma versión no cambia suma de archivos, contraseñas, llaves del portal, clave de firma ni PID | `pr/probar-central-linux.sh:387-392` (salida 4 y `pasa "CA-2 repetir con la misma versión…"`); `pr/probar-central-actualizar.sh:226` `pasa "2 CA-2 repetir v2 sale con 4 sin cambiar suma, secretos ni MainPID"` | latest, 22.04; el primero también en borrador | Cubierto |
| 3 | MySQL y Kestrel solo en 127.0.0.1 | `pr/probar-central-linux.sh:268-270` `falla "CA-3: MySQL/Kestrel debe escuchar solo en 127.0.0.1"` | latest, 22.04; borrador | Cubierto |
| 3 | Cortafuegos admite solo 80, 443 y SSH | `:272-277`, pero **solo si `ufw` está activo** (`if grep -q '^Status: active'`); si no, no se evalúa | latest, 22.04 | Parcial |
| 3 | La configuración de SSH queda igual byte a byte | `:278` `sha256sum` de `sshd_config` + `sshd_config.d/*` contra `$SSH_ANTES` | ídem | Cubierto (solo `sshd_config`; las reglas de ufw para SSH no se comparan) |
| 4 | Clave en 400, dueño el servicio, carpeta 700; otro usuario no la lee | `:354-355` (`stat` 400/700) y `:356` `! runuser -u nobody -- cat` | latest, 22.04 | Cubierto |
| 4 | Huella mostrada igual a la de `openssl` | `:358` `grep -q "$H" … falla "CA-4: la huella mostrada no es la de openssl"` | ídem | Cubierto |
| 4 | Una sucursal de prueba con esa pública activa una versión firmada | `:362-365` solo verifica una firma con `openssl dgst -verify` contra `pki/firma-versiones.pub`; **ninguna sucursal activa una versión** | — | **Parcial (hueco alto)** |
| 5 | `archivo:` con pública, RSA o P-384 sale con 3, sin cambios | `pr/probar-central-linux.sh:219` `pasa "CA-5 archivo: con pública, RSA y P-384 sale con 3 sin carpeta"`; unidad `:70` | latest, 22.04 | Cubierto |
| 5 | Reinstalar sin `--reemplazar-clave-firma` conserva la clave | `:417` `pasa "CA-5 conserva la clave, repite el aviso … solo reemplaza con confirmación"` | ídem | Cubierto |
| 5 | El respaldo diario no contiene la clave | `pr/probar-central-respaldo.sh:244-250` `falla "R-4: el respaldo trae la clave de firma …"` (cuerpo de la clave buscado en todo el respaldo) | latest, 22.04 (solo matriz completa) | Cubierto |
| 6 | El analizador de secretos no encuentra nada en el paquete | `pr/probar-central-linux.sh:257-260`: gitleaks **solo si está instalado**; si no, `echo "OMITE …"` y el guion sigue verde; además escanea una copia de `configuracion pki lib plantillas`, no del paquete entero | latest, 22.04 (si la imagen lo trae) | **Parcial (hueco alto)** |
| 6 | …ni en el repositorio | `.github/workflows/secretos.yml` (gitleaks fijado por digest, `:44-46`), flujo aparte | latest | Cubierto |
| 6 | La lista de procesos no muestra secretos | `pr/probar-central-linux.sh:250-255` `falla "CA-6: un secreto apareció en la lista de procesos"` (muestreo cada 0,2 s, ≥50 líneas) | latest, 22.04; borrador | Cubierto |
| 7 | `central_app` sin `CREATE`, `ALTER`, `DROP`, ni `UPDATE`/`DELETE` sobre `core_bitacora` | `pr/probar-central-linux.sh:366-370` (`grep -qi 'denied'` por cada sentencia) | latest, 22.04 | Cubierto |
| 7 | El servicio arranca en «solo verificar» | `:362-363` `EjecutarAlArrancar=false` y el servicio no carga `migrar.env`; no se arranca con una migración pendiente para ver que solo verifica | latest, 22.04 | Parcial (por configuración, no por comportamiento) |
| 8 | Una migración rota vuelve atrás: base y archivos, salud, salida 1, volcado `antes-de-volver-atras` | `pr/probar-central-actualizar.sh:248-251` `pasa "3 v3 con migración rota: 1, restauró, VERSION y HUELLA de v2, suma y unidades iguales, fila 7, un antes-de-volver-atras con la fila 7"` | latest, 22.04 (matriz completa) | Cubierto |
| 9 | El respaldo se escribe en el montaje remoto simulado y se verifica | `pr/probar-central-respaldo.sh:177` (`mount -t tmpfs` como remoto) y `:234` `pasa "R-3 primer respaldo … --verificar"` | matriz completa | Cubierto |
| 9 | Uno alterado se rechaza | `:456` `pasa "R-10 negativas: alterado y clave equivocada (1) …"` | ídem | Cubierto |
| 9 | Restaurar en un contenedor limpio: mismas filas, llaves del portal y mismo inicio de sesión | `:482` `pasa "R-10 restaurar: 4, filas, llaves, contraseñas, clave de firma y temporizador iguales; el mismo inicio de sesión entra"` (`:410-411` registra sesión 200) | ídem | Cubierto |
| 10 | La invitación solo en la terminal; no en `instalacion.log` ni en el journal | `pr/probar-central-linux.sh:373-381` (dos invitaciones; `grep -rqF` en `registro/` y en el journal) | latest, 22.04; borrador | Cubierto |
| 11 | Sin respaldo verificado, `purgable_hasta` sigue en 0 | `Sincronizacion/Central/RespaldoDelCentralPruebas.cs:65` `IT713_7_CA11_sin_respaldo_o_con_respaldo_fallido_nada_avanza_y_no_hay_bitacora`; shell `pr/probar-central-respaldo.sh:316` R-5 | backend (integración) y matriz completa | Cubierto |
| 11 | Tras uno verificado es igual a `recibido_hasta` de la instantánea | `RespaldoDelCentralPruebas.cs:80` `…un_respaldo_correcto_avanza_cada_sucursal_y_nunca_la_baja`; R-5 `:316` «avanza A=50, B=30» | ídem | Cubierto |
| 11 | Respaldo fallido, época distinta o valor menor no lo cambian | `RespaldoDelCentralPruebas.cs:65, 99, 122, 153`; R-5/R-6 (`:316`, `:349`) | ídem | Cubierto |
| 11 | Queda la bitácora | `RespaldoDelCentralPruebas.cs:36` (cuenta `purgable_avanzado`) y `:90`; R-5 «2 bitácoras» | ídem | Cubierto |
| 12 | El instalador de sucursal sobre `ROL=central` sale con 3 sin cambios | `pr/probar-central-linux.sh:427` (`RC = 3` y `suma "$C"` igual) | latest, 22.04 | Cubierto |
| 12 | …y al revés (el central sobre una carpeta de sucursal) | `:219-223` (`RC = 3` y `[ ! -e "$T/suc/servidor" ]`): comprueba que no creó el servidor, no la suma de toda la carpeta | latest, 22.04; borrador | Parcial (menor) |

Resumen: 12 criterios, 29 sub-afirmaciones: 24 cubiertas, 5 parciales (CA-3 ufw, CA-4 sucursal, CA-6 paquete, CA-7 «solo verificar», CA-12 al revés), 0 sin prueba.

## 2. Huecos por gravedad

**Alta (seguridad, secretos, clave de firma)**
1. **CA-4: ninguna sucursal activa una versión firmada con la pública del central.** Hoy se verifica con `openssl`, no con el verificador que usa el producto. Ficha propuesta: «IT-nnn: una sucursal de prueba activa una versión firmada por el central y rechaza una firmada con otra clave» (toca `src/backend/Pruebas/Integracion/Sincronizacion/Central/VersionesPruebas.cs` si ya prueba la firma, o un archivo nuevo junto a él; solo pruebas). Mutación que debe morir (DEC-110): aceptar la versión sin verificar la firma, o verificar contra la pública equivocada → la sucursal la activa y la aserción de «rechazada» falla.
2. **CA-6: gitleaks puede saltarse sin que nada se ponga rojo.** `probar-central-linux.sh:257,261` imprime `OMITE` y sigue. Ficha propuesta: «IT-nnn: en la CI, que falte gitleaks sea rojo» (toca `pr/probar-central-linux.sh`, p. ej. exigir `GITLEAKS_OBLIGATORIO=1` en `instalador-central.yml`). Mutación: quitar gitleaks de la imagen debe poner el job en rojo; plantar un secreto falso en `lib/` debe poner el job en rojo.

**Media**
3. **CA-3: cortafuegos.** La aserción de «solo 80, 443 y SSH» depende de que `ufw` esté activo en el contenedor; si no, no se evalúa y el guion pasa. Ficha propuesta: activar `ufw` en la prueba o declararlo como no verificable en la CI. Mutación: abrir 5080 con `ufw allow` debe fallar el guion.
4. **CA-7: «solo verificar».** Se prueba la configuración (`EjecutarAlArrancar=false`), no el comportamiento. Ficha propuesta: arrancar el servicio con una migración pendiente y comprobar que no la aplica y avisa (`ComandosDelCentralPruebas.cs`). Mutación: `EjecutarAlArrancar=true` con migración pendiente debe aplicarla y fallar la aserción.

**Baja**
5. **CA-12 al revés:** compara `! -e servidor`, no la suma de la carpeta (la otra dirección sí compara `suma`). Ficha propuesta: usar `suma "$T/suc"` antes y después en `:219-223`.
6. **Etiqueta equivocada:** `pr/probar-central-linux.sh:25` y `:27` marcan `shellcheck` y `bash -n` como «CA-11», pero CA-11 es `purgable_hasta`; un lector del acta cree que CA-11 está cubierto por un lint. Cambiar la etiqueta (una línea).

## 3. Lo que solo corre en el borrador o solo en la matriz completa
- **Borrador (IT-886, `probar-central-linux.sh` en latest):** CA-1, CA-2, CA-3, CA-4, CA-5, CA-6 (procesos y gitleaks si hay), CA-7, CA-10 y CA-12.
- **Solo al marcar listo (matriz completa):** CA-8 (`probar-central-actualizar.sh`), CA-9 (`probar-central-respaldo.sh`), la parte de shell de CA-11 y el desinstalar (`probar-central-desinstalar.sh`); y todo lo anterior otra vez en 22.04.
- **Solo en el flujo del backend (no en `instalador-central.yml`):** la parte de servidor de CA-11 (`RespaldoDelCentralPruebas.cs`).
- Consecuencia: un PR en borrador puede estar verde y romper CA-8, CA-9 o CA-11; quien toque `instalar.sh`, `lib/actualizar.sh` o `respaldo.sh` debe esperar la matriz completa.

## 4. Si Ortega retira `ubuntu-22.04` (pregunta D-d de IT-1135)
Ningún criterio pierde su única cobertura: todos los CA cubiertos corren también en latest. Se pierde la evidencia de compatibilidad con la versión anterior de systemd, de las bibliotecas de MySQL y de Caddy (lo que `instalador.yml` ya cubre solo parcialmente); se ahorra un 50 % de minutos de la matriz completa. Riesgo: un cliente con 22.04 sin evidencia. Decide Ortega.

## 5. Notas
- No se corrió ninguna prueba ni se tocó ninguna otra cosa: lectura de `main`. `shellcheck` y `pwsh` no existen en el equipo del cotejo; el lint de la CI no se verificó aquí.
- Sin IP, dominios ni datos reales (solo `127.0.0.1` y nombres de prueba).
