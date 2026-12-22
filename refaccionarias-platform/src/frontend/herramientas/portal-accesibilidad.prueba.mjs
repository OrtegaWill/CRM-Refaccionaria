import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';
import {
  camposUiSinEtiqueta,
  encabezadosSinScope,
  erroresSinAnuncio as erroresDeClaseSinAnuncio,
  tablasSinNombre,
} from './accesibilidad.mjs';

/**
 * IT-669: guarda estática de accesibilidad de las pantallas del portal. Revisa la fuente, porque
 * una prueba sobre el DOM no detecta que se quite una etiqueta de la plantilla.
 */
const etiquetas = (texto, nombre) => texto.match(new RegExp(`<${nombre}\\b[^>]*>`, 'gs')) ?? [];

/** `input` y `select` sin `aria-label` y sin `<label>` que los envuelva o los apunte con `for`. */
export function camposSinEtiqueta(texto) {
  return [...etiquetas(texto, 'input'), ...etiquetas(texto, 'select')].filter((e) => {
    if (
      /\btype\s*=\s*"hidden"/.test(e) ||
      /\baria-label(?:ledby)?\s*=|\[attr\.aria-label\]/.test(e)
    )
      return false;
    const id = /\bid\s*=\s*"([^"]+)"/.exec(e)?.[1];
    if (id && new RegExp(`<label\\b[^>]*\\bfor\\s*=\\s*"${id}"`).test(texto)) return false;
    const i = texto.indexOf(e);
    const antes = texto.slice(0, i);
    const envuelto = antes.lastIndexOf('<label') > antes.lastIndexOf('</label>');
    return !envuelto;
  });
}

/** Botones sin texto visible (solo un icono) y sin nombre accesible. */
export function botonesDeIconoSinNombre(texto) {
  const salida = [];
  for (const m of texto.matchAll(/<button\b([^>]*)>([\s\S]*?)<\/button>/g)) {
    const visible = m[2].replace(/<svg\b[\s\S]*?<\/svg>|<svg\b[^>]*\/>/g, '').trim();
    if (!visible && !/\baria-label(?:ledby)?\s*=|\[attr\.aria-label\]/.test(m[1]))
      salida.push(m[0]);
  }
  return salida;
}

/** Mensajes de error escritos a mano (`class="error"`) sin `role="alert"` ni `aria-live`. */
export function erroresSinAnuncio(texto) {
  return etiquetas(texto, 'p').filter(
    (e) => /class\s*=\s*"[^"]*\berror\b/.test(e) && !/role\s*=\s*"alert"|aria-live/.test(e),
  );
}

/** Los avisos de peligro ya son `role="alert"` por el componente; aquí solo no deben deshacerlo. */
export function avisosDePeligroSinRolPropio(texto) {
  return etiquetas(texto, 'ui-aviso').filter(
    (e) => /tono\s*=\s*"peligro"/.test(e) && /\brole\s*=\s*"(?!alert)/.test(e),
  );
}

describe('Accesibilidad de las pantallas del portal (IT-669)', () => {
  const pantallas = archivosDe(['bibliotecas/portal/pantallas'], ['.ts']);

  it('hay pantallas que revisar', () => {
    expect(pantallas.length).toBeGreaterThan(8);
  });

  /**
   * IT-768: todo lo que la guarda exige a una pantalla del portal. Los detectores compartidos
   * (ui-campo, tablas, clases error) viven aquí junto a los propios: la prueba de cada pantalla los
   * aplica a través de esta función, y una prueba de borde comprueba que cada uno sigue dentro.
   */
  function revisionDePantalla(texto) {
    return {
      camposSinEtiqueta: camposSinEtiqueta(texto),
      botonesDeIconoSinNombre: botonesDeIconoSinNombre(texto),
      erroresSinAnuncio: erroresSinAnuncio(texto),
      avisosDePeligroSinRolPropio: avisosDePeligroSinRolPropio(texto),
      camposUiSinEtiqueta: camposUiSinEtiqueta(texto),
      encabezadosSinScope: encabezadosSinScope(texto),
      tablasSinNombre: tablasSinNombre(texto),
      erroresDeClaseSinAnuncio: erroresDeClaseSinAnuncio(texto),
    };
  }

  const SIN_HALLAZGOS = {
    camposSinEtiqueta: [],
    botonesDeIconoSinNombre: [],
    erroresSinAnuncio: [],
    avisosDePeligroSinRolPropio: [],
    camposUiSinEtiqueta: [],
    encabezadosSinScope: [],
    tablasSinNombre: [],
    erroresDeClaseSinAnuncio: [],
  };

  for (const p of pantallas) {
    it(`${p.ruta}: campos con etiqueta, botones con nombre y errores anunciados`, () => {
      expect(revisionDePantalla(p.texto)).toEqual(SIN_HALLAZGOS);
    });
  }

  it('las listas del portal tienen nombre accesible', () => {
    for (const p of pantallas.filter((x) => x.texto.includes('<ul class="lista"'))) {
      expect(p.texto, p.ruta).not.toMatch(/<ul class="lista">/);
    }
  });

  it('el detector marca un campo sin etiqueta', () => {
    expect(camposSinEtiqueta('<select id="a"></select>')).toHaveLength(1);
    expect(camposSinEtiqueta('<label for="a">A</label><select id="a"></select>')).toHaveLength(0);
    expect(camposSinEtiqueta('<label><input type="checkbox" /> A</label>')).toHaveLength(0);
    expect(camposSinEtiqueta('<input aria-label="Buscar" />')).toHaveLength(0);
  });

  it('el detector marca un botón de icono sin nombre', () => {
    expect(botonesDeIconoSinNombre('<button><svg [lucideIcon]="i"></svg></button>')).toHaveLength(
      1,
    );
    expect(
      botonesDeIconoSinNombre('<button aria-label="Cerrar"><svg></svg></button>'),
    ).toHaveLength(0);
    expect(botonesDeIconoSinNombre('<button>Guardar</button>')).toHaveLength(0);
  });

  it('el detector marca un ui-campo sin etiqueta (IT-768)', () => {
    expect(camposUiSinEtiqueta('<ui-campo [valor]="v" />')).toHaveLength(1);
    expect(camposUiSinEtiqueta('<ui-campo etiqueta="Monto" [valor]="v" />')).toHaveLength(0);
    // La revisión de pantalla aplica el detector: si se quita de ahí, esto falla.
    expect(revisionDePantalla('<ui-campo [valor]="v" />').camposUiSinEtiqueta).toHaveLength(1);
    expect(revisionDePantalla('<table><tr><th>A</th></tr></table>').tablasSinNombre).toHaveLength(
      1,
    );
    expect(revisionDePantalla('<th>A</th>').encabezadosSinScope).toHaveLength(1);
    expect(
      revisionDePantalla('<p class="error-campo">t</p>').erroresDeClaseSinAnuncio,
    ).toHaveLength(1);
  });

  it('el detector marca un error sin role alert', () => {
    expect(erroresSinAnuncio('<p class="error" id="x">t</p>')).toHaveLength(1);
    expect(erroresSinAnuncio('<p class="error" role="alert">t</p>')).toHaveLength(0);
  });
});
