# Parámetros (administración)

- **Pantalla:** `parametros.ts` (lista) y `parametro-edicion.ts` (panel por nivel). Permiso `core.parametro.editar`.
- **Contrato (SPEC-CORE-002 §5.1):** `GET /core/parametros?modulo&pagina&tamano` y `PUT /core/parametros/{codigo}`, por `ControlServicio`. Las opciones de los parámetros de referencia, por `ReferenciasServicio`.
- **Lista:** sin texto, paginada de 50 en 50 y filtrada por módulo en el servidor.
- **Buscador (IT-076):** por código o descripción, sin acentos ni mayúsculas. La ruta no tiene filtro de texto: al empezar a buscar se leen todas las páginas (de 200) del módulo elegido y se filtra en el cliente; al borrar vuelve la lista paginada.
- **Teclado:** Alt+B enfoca el buscador, Enter abre la coincidencia si es una sola y Escape borra.
- **Trampa:** el buscador escucha `valorChange`, no `buscar`: el texto también se borra desde fuera y `buscar` no repite el último emitido.
- **Nivel organización (D-20, CP-CORE-60):** solo se muestra; no hay campo, guardar ni quitar. La sesión no expone el alcance de los permisos y desde la aplicación nadie lo tiene (DEC-207, opción 1). Si algún día alguien lo tiene, la sesión debe decirlo antes de volver a ofrecerlo (`seOfrece`).
