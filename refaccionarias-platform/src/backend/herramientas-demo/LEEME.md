# herramientas-demo (IT-443, D1; SPEC-DEMO-001)

Herramientas de la instalación de demostración. No viajan en el paquete de producción. Todo dato es ficticio y lleva «DEMO».

## Generador (`GeneradorDemo`)
- `generar --base demo_<n> --semilla <n> --dias 75 --fin AAAA-MM-DD --volumen propuesta|<json> --salida <carpeta> [--solo-maestros] [--migraciones <ruta>]`.
  La cadena de MySQL (administrador) solo por `PLATAFORMA_DEMO_MYSQL`. Salida: `generacion.log` (JSON por línea, sin cuerpos), `conteos.json` (de la base), `rechazos-esperados.json`.
- Códigos: 0 correcto; 2 uso; 3 base sin `demo_`, con datos que no son DEMO, o con variables de entorno `Plataforma__*` (nada se crea); 4 falla de una ruta (el registro dice paso y código) o excepción inesperada (solo su tipo, sin traza); 5 reservado para D2.
- Levanta el servidor real en proceso (`WebApplicationFactory<Program>`, Release, entorno `Demo`). Único reemplazo: `IReloj` (`RelojDeGeneracion`, día 0 a las 08:00 local, solo avanza). Tareas periódicas apagadas por su configuración.
- Pasos: primera configuración y `codigo-primera-pc` (servicios de los comandos), `POST /syn/activacion` con ECDSA P-256 en memoria, sesión con desafío firmado, contraseña aleatoria en memoria; usuarios con roles copiados; motivos; parámetros; CAT, TER, FIN, INV (apertura simulada y aplicada), POS (cajas), CRM (etapas), AUT (paquete ZIP ficticio).
- Idempotencia: `Idempotency-Key` determinista `demo-<semilla>-<paso>`; en rutas no idempotentes (usuarios, roles, PCs, parámetros) se consulta antes.
- Secretos: `Secretos` registra contraseñas, tokens y códigos; `RegistroDeGeneracion` se niega a escribir una línea que los contenga.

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
