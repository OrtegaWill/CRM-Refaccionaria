# Preparador de la demostración (`PreparadorDemo`; IT-445 fase B, SPEC-DEMO-001 §6.4)

Asigna contraseñas temporales a los usuarios DEMO al instalar. No viaja en el paquete de producción; se publica autocontenido en `demo/preparador/` del paquete DEMO.

## Uso (contrato congelado, `instalador/demo/LEEME.md`)
`Plataforma.Herramientas.PreparadorDemo preparar --manifiesto <manifiesto-demo.json>`, con la configuración del servicio instalado: el instalador DEMO carga `servidor.env` (Linux) o el valor `Environment` del servicio (Windows) y corre desde la carpeta `servidor/`. La cadena de la base nunca va como argumento.

Códigos: `0` correcto; `2` uso (argumentos, manifiesto ilegible o sin usuarios activos); `3` protección, sin cambiar nada; `4` falla del caso de uso o del arranque (solo el tipo de la excepción, sin mensaje).

## Qué hace, en orden
1. **Guarda de entorno (R6, DEC-251):** permite exactamente las 8 variables `Plataforma__*` que escribe el instalador (`GuardaDeEntorno.Permitidas`, con su nombre exacto). Cualquier otra `Plataforma__*` o `Plataforma:*`, con o sin `DOTNET_` o `ASPNETCORE_` y sin distinguir mayúsculas, devuelve `3`. Muestra solo los nombres, nunca los valores.
2. Lee el manifiesto (§6.2): `formato` 1, `organizacion.nombre`, `sucursal.codigo`/`nombre`, `usuarios[]` (`nombreAcceso`, `rol`, `activo`).
3. Construye el anfitrión real (`AnfitrionSucursal.Construir`, `RelojSistema`, sin abrir HTTP), como los comandos del servidor. Quita todas las fuentes de configuración y deja solo las variables permitidas y `Preparador.Fijas`, como el generador: cuentas de migrar y operar, enlace, llave del enlace y terminal de desarrollo vacías, CFDI Express apagado y todo el registro a la salida de errores.
4. La base de la cadena debe ser `demo_` seguida de minúsculas, dígitos o guion bajo; si no, devuelve `3`.
5. Coteja con SELECT: la organización (con «DEMO») y la sucursal del manifiesto existen, y cada usuario activo del manifiesto está activo en la base. Si algo falta, o la base no tiene el esquema, devuelve `3`.
6. Corre `VerificadorArranque` y luego `RestablecerContrasena` en proceso, por usuario activo (R1 b, DEMO-D4): una temporal de 8 caracteres que vence en 48 h y exige el cambio al entrar. Las sesiones del usuario se cierran.
7. Solo si todos salieron bien, imprime una vez, en la salida estándar, `usuario · rol · contraseña temporal · vence` (UTC).

**No** genera el código de la PC: lo emite el instalador con `comando codigo-primera-pc --confirmar` (§7.1 punto 4).

## Reintentar
Es seguro: cada corrida emite temporales nuevas y las anteriores dejan de servir. Si un usuario falla no se imprime ninguna contraseña; se corrige y se repite.

## Contratos y tablas
- Usa `RestablecerContrasena` (CORE, servicio de aplicación) y `VerificadorArranque` (anfitrión).
- Lee por SELECT `core_organizacion`, `core_empresa`, `core_sucursal` y `core_usuario`. No escribe por SQL.

## Pruebas (`PreparadorDemo.Pruebas`)
- Una base DEMO real hecha con el generador (`--solo-maestros`) y un manifiesto §6.2 escrito por la prueba. Las variables van en el **entorno real** del proceso, en una colección sin paralelismo.
- CP-DEMO-305 (entra con la temporal, la cambia y la temporal deja de servir; reintento), M9 (secretos solo en stdout: ni en errores, ni en la consola, ni en archivos), M7 (base sin `demo_`), R6 (variables ajenas y manifiesto de otra organización), uso `2` y la lista permitida comparada con `instalar.sh` e `instalar.ps1`.
- MySQL: `PLATAFORMA_MYSQL_PRUEBAS` o Testcontainers con usuario `root` (con el usuario por omisión, `mysql`, no hay permiso sobre las bases `demo_*`).

## Trampas
- El servidor (host) de la cadena no se valida, igual que en el generador. La guarda es el nombre `demo_` más el cotejo con la organización DEMO del manifiesto.
- `Entrada.Main`, no instrucciones de nivel superior: chocarían con el `Program` del servidor (CS0436 con `-warnaserror`).
- Si el instalador agrega una variable a `servidor.env`, hay que agregarla a `Permitidas`; la prueba de la lista permitida falla para avisarlo.
