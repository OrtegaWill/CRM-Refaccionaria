# Propuesta: autorización de PC que no depende del navegador ni de la URL (7-dic-2026)

Estado: **propuesta, sin aprobar**. Cambia SPEC-SYN-001 y ADR-016 (decide Ortega, DEC-032).

## Requisito de Ortega
Registrar la PC y autorizarla **una sola vez**. No se vuelve a pedir al cambiar de navegador,
apagar y encender, o cambiar de IP/URL. La identidad debe ser persistente.

## Por qué hoy no se logra
La clave de la PC vive en el IndexedDB del navegador (por navegador, perfil y origen). Nada que
viva dentro de un navegador puede cumplir el requisito. La identidad debe vivir **en el sistema
operativo**, que Edge y Chrome comparten.

## Propuesta: certificado de cliente por PC (mTLS) en el almacén de Windows
1. **Autorizar (una vez).** El administrador genera el código de 8 dígitos (ya existe). En la PC se
   ejecuta `activar-pc.ps1` (junto a `confiar-pc.ps1`, con el mismo estilo del instalador) con ese código.
2. **Claves.** El script crea el par de claves en el almacén de Windows (CNG), **no exportable** y
   respaldado por TPM si existe. Envía al servidor solo la solicitud de certificado (CSR) y el código.
   La clave privada nunca sale de la PC ni pasa por el servidor.
3. **Emisión.** La API valida el código (guardado solo como SHA-256, un uso, 15 min), firma con la
   autoridad local que ya crea el instalador un certificado de cliente (uso `clientAuth`, nombre =
   identificador de la PC) y lo registra en `syn_dispositivo` (huella y serie), ligado a sucursal y caja.
4. **Uso diario.** Edge y Chrome presentan el certificado solos en el saludo TLS, con cualquier URL o
   IP del servidor. Una política de navegador (`AutoSelectCertificateForUrls`) que instala el script evita
   que pregunten cuál certificado usar. El servidor (Kestrel, modo "permitir certificado") valida la
   cadena contra la autoridad local y busca la huella en `syn_dispositivo` **en cada petición**: suspendida o
   revocada = 403 inmediato, con el motivo.
5. **Sin certificado o no reconocido.** La pantalla dice: «Esta computadora no está autorizada. Pide al
   administrador un código y ejecuta *Activar PC*», sin pedir el código dentro del navegador.
6. **No se usa como identidad** MAC, IP, nombre de Windows ni cookies (solo contexto/historial).
7. **Sin Internet.** Todo es local. La sincronización central podrá consolidar `syn_dispositivo` después.

Resultado frente al requisito: cambiar de navegador (Edge/Chrome), apagar, cambiar IP o URL **no** vuelve
a pedir autorización. La PC en la red sin certificado no opera (el inicio de sesión ya exige dispositivo).

## Reutiliza / cambia
- Reutiliza `syn_dispositivo`, códigos de activación, estados activa/suspendida/revocada, `confiar-pc`
  y la autoridad local. Añade columnas de huella y serie (migración mínima).
- Cambia: el navegador deja de generar y guardar claves; el desafío-respuesta ECDSA de la sesión se
  sustituye por la identidad del certificado (se conserva en Development/Pruebas). ADR nuevo.
- Portal (misma iteración o siguiente): reasignar caja, listar por sucursal, historial de accesos por PC.

## Riesgos y límites (con honestidad)
- **Firefox** usa su propio almacén: no cubierto sin pasos extra. Edge y Chrome sí.
- **Linux/macOS** y **tabletas/teléfonos**: otro procedimiento; fuera del alcance inicial.
- **Terminación TLS:** hay que verificar en el instalador si Kestrel termina el TLS directamente; si hay un
  proxy delante, debe pasar el certificado de cliente.
- **Caducidad:** certificados de 2 años con renovación asistida; hay que definirlo.
- **Copia del disco:** la clave no exportable/TPM lo mitiga; no es absoluto sin TPM.
- Requiere ejecutar un script en cada PC una sola vez (y permisos de administrador local si se usa el
  almacén de equipo).

## Alternativas descartadas
- Servicio local con DPAPI/TPM (fase 2 anterior): mismo resultado, pero software residente por PC y más
  superficie. El certificado en el almacén logra lo mismo con piezas ya existentes.
- Origen canónico/aviso de dirección: no resuelve cambiar de navegador.

## Plan (si se aprueba)
1. ADR + cambio a SPEC-SYN-001 (coordinador, Opus; decide Ortega).
2. Servidor: emisión de certificado, modo mTLS, validación por petición, migración, pruebas de
   integración (activación, código usado/vencido, revocada/suspendida, certificado ajeno o caducado,
   PC sin certificado). Revisión Opus (seguridad).
3. Instalador: `activar-pc.ps1/.sh`, política de selección automática, pruebas del instalador.
4. Frontend: quitar la activación en el navegador, mensajes por motivo.
5. Portal: reasignar, por sucursal, historial.
6. Verificación manual en la laptop de ensayo: activar una vez; cerrar y reabrir; Edge y Chrome;
   `localhost` e IP; revocar/suspender (403 claro); volver a autorizar.

Antes del paso 2 se verifica la terminación TLS y el comportamiento de Edge/Chrome con certificado
de cliente en la laptop de ensayo (prueba corta).
