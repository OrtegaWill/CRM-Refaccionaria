# IT-227 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (lectura; la integración y la batería quedan a la CI).

Alcance: commits 729a13ec, a2a4f1c1 y 768dc17b, contra la ficha y H6. Solo lectura, sin compilar ni mutaciones (no aplican).

- Reserva: los archivos tocados están en TER, CAT, AUT, sus LEEME y la ficha.
- H6: todas las sentencias listadas filtran por empresa (las líneas de la auditoría se cotejaron contra la base del commit). `Condiciones.cs:109` ya filtraba y `:151` es un INSERT con `empresa_id`. `aut_version_error` no tiene la columna: se filtra por su versión visible.
- Parámetros: `@e` se liga en cada sentencia cambiada, sin choque con `@i*` ni con `Utiles.Origen` (`@ahora`, `@u`, `@dsp`); los `origen` reutilizados no traían `@e`.
- Comportamiento: las tablas filtradas tienen `empresa_id NOT NULL`. Los UPDATE de `aut_version_catalogo` (`NULL` admitido) actúan sobre versiones insertadas con la empresa de la sesión o leídas con `propia: true`. La lectura de errores conserva las versiones de plataforma.

Bloqueantes: ninguno.

Menores (fuera de la lista de H6, ya declarados por el programador; conviene encolarlos):
- `Terceros/Terceros.Aplicacion/Terceros.cs:182`: roles de duplicados sin `empresa_id` (identificadores salidos de lectura filtrada).
- `Catalogo/Catalogo.Aplicacion/Conceptos.cs:643`: UPDATE de `cat_servicio_detalle` sin `empresa_id`.

No verificado: compilación, formato, arquitectura e integración (reportadas por el programador, no repetidas); pruebas de volumen de AUT y de REP; la fusión de main (209ce984). No se barrieron sentencias ajenas a H6.

Limpieza: sin procesos ni contenedores propios.
