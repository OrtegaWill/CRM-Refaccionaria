# herramientas-demo (IT-443 D1, IT-444 D2; SPEC-DEMO-001)

Herramientas de la instalación de demostración. No viajan en el paquete de producción. Todo dato es ficticio y lleva «DEMO».

## Generador (`GeneradorDemo`)
- `generar --base demo_<n> --semilla <n> --dias 75 --fin AAAA-MM-DD --volumen propuesta|<json> --salida <carpeta> [--solo-maestros] [--migraciones <ruta>]`.
  La cadena de MySQL (administrador) solo por `PLATAFORMA_DEMO_MYSQL`. Salida: `generacion.log` (JSON por línea, sin cuerpos), `conteos.json` (de la base), `rechazos-esperados.json`.
- Códigos: 0 correcto; 2 uso; 3 base sin `demo_`, con datos que no son DEMO, con variables `Plataforma__*` o MySQL no local ni declarado (nada se crea); 4 falla de una ruta o excepción inesperada (solo su tipo); 5 validación con violaciones.
- Levanta el servidor real en proceso (`WebApplicationFactory<Program>`, Release, entorno `Demo`). Único reemplazo: `IReloj` (`RelojDeGeneracion`, día 0 a las 08:00 local, solo avanza). Tareas periódicas apagadas por su configuración.
- Pasos: primera configuración y `codigo-primera-pc` (servicios de los comandos), `POST /syn/activacion` con ECDSA P-256 en memoria, sesión con desafío firmado, contraseña aleatoria en memoria; usuarios con roles copiados; motivos; parámetros; CAT, TER, FIN, INV (apertura simulada y aplicada), POS (cajas), CRM (etapas), AUT (paquete ZIP ficticio).
- Idempotencia: `Idempotency-Key` determinista `demo-<semilla>-<paso>`; en rutas no idempotentes (usuarios, roles, PCs, parámetros) se consulta antes.
- Secretos: `Secretos` registra contraseñas, tokens y códigos; `RegistroDeGeneracion` se niega a escribir una línea que los contenga.

## D2 (IT-444): historial, validar, volcar
- `generar` sin `--solo-maestros`: maestros y luego `Historial/Historia.cs` del día `fin − días + 1` al `fin`; por día y caja: sesión del cajero (se renueva cada 5 min: el acceso vence a los 15 min del reloj), turno 09:00, 12 ventas por `POST /pos/ventas` (efectivo o tarjeta + efectivo), corte 19:00 con lo esperado. Escribe `historial.json` (desde, hasta, días, semilla).
- Contraseñas de cajeros: el administrador las restablece en el día 0 (`/core/usuarios/{id}/restablecer-contrasena`) y el cajero la cambia por una aleatoria en memoria.
- **Reanudación:** repetir `generar` sobre la misma base repite pasos con los mismos identificadores (UUIDv7 deterministas, `Historia.IdDeterminista`) y claves; el corte de un turno ya cerrado se salta.
- `validar --base --salida`: reglas RC-01 a RC-11 (`Validacion/ReglasDeConsistencia.cs`, puras) + las `IVerificacionDeDatos` del servidor en proceso (= `verificar-datos`) → `validacion.json`/`.md`; código 5 con violaciones.
- `volcar --base --salida`: valida, `mysqldump` (§6.3, contraseña en archivo de opciones 0600 temporal) a `demo.sql.gz` y `manifiesto-demo.json` (§6.2; `huellaMigraciones` = `huella.sh`).
- m9: `Plataforma:Fiscal:CfdiExpress:Activo=false` y tareas fiscales apagadas también con `UseSetting` (el servidor lee configuración antes de `Build()`). m10: MySQL local o el declarado en `PLATAFORMA_DEMO_MYSQL_SERVIDOR` (`servidor:puerto`).
- Pendiente (ver ficha): escenarios §5, compras, devoluciones, cancelaciones, ajustes, traspasos, conteo, retiros, arqueo, diferencias, crédito/abonos, CRM.

## Excepciones a R1 (aprobadas por el coordinador)
- Servicios de aplicación de los comandos (`PrimeraConfiguracion`, `GenerarCodigoDeLaPrimeraPc`) en proceso.
- **Reanudación:** si la base ya estaba configurada, el generador llama en proceso a `RestablecerContrasena` del administrador para recuperar su sesión (sin ruta HTTP; la temporal solo vive en memoria).
- Lecturas por SQL (solo SELECT): id del administrador, nombres de PCs del generador, conteos.

## Trampas
- Una clave de idempotencia repetida con otro cuerpo da 422: usa una base nueva tras una corrida fallida.
- Cada corrida registra su propia PC del generador (`GENERADOR DEMO`, `GENERADOR DEMO 2`…): el nombre es único y la llave anterior ya no existe.
- Contraseñas: 4 a 8 caracteres (DEC-085). Claves de catálogo de CORE: 1 a 20. Clientes: `confirmaDistinto`. Rol Comprador: alcance de empresa.
- `Entrada.Main` y no instrucciones de nivel superior: chocarían con el `Program` del servidor.
- Pruebas: `GeneradorDemo.Pruebas`, contra `PLATAFORMA_MYSQL_PRUEBAS`, base `demo_*` propia que se borra.

## Preparador (`PreparadorDemo`)
Esqueleto: devuelve 2. IT-445 lo completa.
