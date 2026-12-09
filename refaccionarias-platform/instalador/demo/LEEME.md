# Instalación de pruebas / demostración (IT-445, SPEC-DEMO-001 §6.4, §6.5, §7)

Variante del instalador que **envuelve** al real sin modificarlo (`instalador/{linux,windows,comun}` no se tocan). Instala el paquete DEMO (paquete normal + `demo/`) en un equipo limpio con una base ficticia precargada. **No usar en operación.** Guía de uso: `docs/Demo-BD/guia-instalacion-demo.md`.

## Piezas
| Archivo | Qué hace |
|---|---|
| `instalar-demo.sh` · `instalar-demo.ps1` | Verifica, se niega ante lo no DEMO, llama al instalador real con `--restaurar-base demo.sql.gz` (carga el volcado, migra, verifica), corre `verificar-datos`, comprueba la salud, ejecuta el preparador y emite el código de la PC |
| `lib/demo-comun.sh` · `lib/demo-comun.ps1` | Verificaciones (§7.1-§7.2), registro sin secretos, filtro en memoria de la salida |
| `empaquetar-demo.sh` | Paquete normal + `demo/` (volcado, manifiesto, preparador, guiones); recalcula `HUELLA`; rechaza volcado o migraciones que no coinciden con el manifiesto |
| `regenerar-demo.sh` | Un comando (IT-471: la base generada ya lleva los 17 catálogos del SAT y `manifiesto-demo.json` trae `catalogosSat`; el ZIP sigue en el paquete porque el instalador normal lo necesita y repetir su carga no cambia nada): compila, MySQL de trabajo (Compose propio, se borra), `generar`, `validar`, `volcar`, paquetes Linux y Windows |
| `pruebas/probar-demo-linux.sh` · `probar-demo-windows.ps1` | CP-DEMO-301 a 304 y 306; `--solo-negativas` (Linux) corre sin servidor ni MySQL |

## Contratos
- **Usa:** instalador real (`instalar.sh|ps1 … --restaurar-base`), `comando.sh|ps1 verificar-datos | codigo-primera-pc --confirmar`, el generador congelado (SPEC-DEMO-001 §6.1) y el manifiesto §6.2 (campos: `formato`, `huellaMigraciones`, `sha256Volcado`, `organizacion.*`, `sucursal.*`, `historial.*`, `usuarios[]`).
- **Preparador (§6.4):** `demo/preparador/Plataforma.Herramientas.PreparadorDemo[.exe] preparar --manifiesto <archivo>` con la configuración del servicio; salida `0|2|3|4`; la tabla de contraseñas **solo por la salida estándar**. **Pendiente (fase B, tras IT-443):** el preparador real (`PreparadorDemo/Preparador.cs`, `Preparacion/**`); mientras tanto las pruebas usan `pruebas/preparador-simulado.sh` y un exe de prueba (Windows) con el mismo contrato (CP-DEMO-305 queda para la fase B).
- Parámetros: ver `./instalar-demo.sh --ayuda`. Salida: `0` correcto, `2` uso, `3` se niega (no cambió nada), `1` falló un paso ya iniciado.

## Decisiones de diseño
- La carga de la base usa `--restaurar-base` del instalador real (equivale a «vaciar y cargar con la cuenta de migrar» de §7.1, sin leer secretos). Consecuencia: el instalador real no ejecuta `primera-configuracion` ni emite contraseña o código; el filtro de salida es defensa adicional. Tampoco guarda `parametros-instalacion.env`: la protección distingue por `VERSION`.
- Para reinstalar: `desinstalar.sh|ps1 --borrar-todo` y volver a instalar (la variante nunca instala encima).
- MySQL propio de la demo: `--mysql instalar` con `--mysql-puerto 3307` (el instalador real admite otro puerto).

## Trampas
- Los `.ps1` llevan BOM UTF-8 (Windows PowerShell 5.1 lee los acentos así).
- `huellaMigraciones` se calcula igual que `comun/huella.sh` sobre `migraciones/`; el paquete DEMO debe armarse del mismo commit que el volcado.
- El PR en borrador no corre Windows (DEC-109): marcarlo listo para CP-DEMO-306.
