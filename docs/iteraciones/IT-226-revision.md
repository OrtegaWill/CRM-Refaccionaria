# IT-226 — Revisión (ciclo 1 de 2): PASA

Revisado e4d81e3f contra main, con mirada de seguridad. Solo lectura, sin contenedores ni instalaciones.

- **Reserva:** los 5 archivos del cambio están dentro.
- **IN-3:** PASA. Al sistema solo llega la salida de `openssl x509` (`confiar-pc.sh:18,35,37`); huella, sujeto, nombre y `CA:TRUE` salen de ese mismo certificado y NSS recibe `$DESTINO` (`:46`). Dos bloques CERTIFICATE, TRUSTED o X509 se rechazan (`:20-21`).
- **Sondas sin instalar (OpenSSL 3.0.2, scratchpad):** de dos certificados sale un solo bloque; los atributos de TRUSTED se eliminan; X509 CERTIFICATE se cuenta; DER cuenta 0 y se rechaza.
- **Distribución a las PC:** sin cambio. Los dos instaladores entregan `autoridad-local.crt` en PEM con un solo certificado (`linux/instalar.sh:448`, `windows/instalar.ps1:434`, `windows/lib/comun.ps1:123`).
- **IN-2 (texto):** PASA. 730 días, 10 años, umbral de 30 días, mensaje, reinicio, rutas por omisión y parámetros guardados coinciden con los instaladores.

## Menores (no bloquean)
- `linux/confiar-pc.sh:22` (anterior a la iteración): `grep 'CA:TRUE'` sobre todo el texto acepta una hoja con `CN=CA:TRUE` (comprobado: el sujeto contiene la cadena y la restricción es CA:FALSE). Requiere además confirmar su huella. Sugerencia: mirar solo `-ext basicConstraints`.
- `windows/confiar-pc.ps1` no rechaza varios certificados; instala solo el que lee. Ya declarado en la ficha.
- Un archivo DER se rechaza con «trae 0»; el instalador no entrega DER.

## No verificado
- `probar-confiar-pc-linux.sh` y `probar-linux.sh` no se corrieron (cambian el almacén de confianza). No se encontró pull request de la rama: sin CI. No fusionar sin CI en verde (Linux y Windows).
- Mutaciones: no ejecutadas. Por lectura, instalar el archivo completo falla en la prueba (`:68`, `:86`) y aceptar dos certificados falla en `:53-55`; la evidencia de ejecución es la del programador.

Limpieza: sin procesos ni contenedores propios.
