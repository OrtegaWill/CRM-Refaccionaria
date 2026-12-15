import { describe, expect, it } from 'vitest';
import { archivosDe } from './archivos.mjs';

/**
 * IT-670: accesibilidad de las pantallas del taller, revisada sobre la fuente de las plantillas
 * (en línea en los `.ts`). Campos con etiqueta, botones de icono con nombre, tablas con `th scope`
 * y estados con texto además del color.
 */
const ETIQUETA = /<(input|select|textarea)\b[^>]*>/gs;
const BOTON = /<button\b[^>]*>(.*?)<\/button>/gs;

function nombrado(a) {
  return /\baria-label(?:ledby)?\s*=|\[attr\.aria-label(?:ledby)?\]\s*=|\[aria-label\]\s*=/.test(a);
}

/** Campos sin nombre accesible: ni aria-label, ni `<label>` que los envuelva, ni `for`/`id`. */
export function camposSinEtiqueta(texto) {
  const malos = [];
  for (const m of texto.matchAll(ETIQUETA)) {
    const tag = m[0];
    if (/\btype\s*=\s*"hidden"/.test(tag) || nombrado(tag)) continue;
    const antes = texto.slice(0, m.index);
    const dentro = antes.lastIndexOf('<label') > antes.lastIndexOf('</label>');
    if (dentro) continue;
    const id = /\bid\s*=\s*"([^"]+)"/.exec(tag) ?? /\[id\]\s*=\s*"([^"]+)"/.exec(tag);
    if (
      id &&
      new RegExp(`for\\s*=\\s*"${id[1].replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}"|\\[for\\]`).test(
        texto,
      )
    )
      continue;
    malos.push(tag.slice(0, 80));
  }
  return malos;
}

/** Botones sin texto visible (solo icono) y sin nombre accesible. */
export function botonesSinNombre(texto) {
  const malos = [];
  for (const m of texto.matchAll(/<button\b([^>]*)>(.*?)<\/button>/gs)) {
    const visible = m[2]
      .replace(/<svg\b[^>]*>(?:<\/svg>)?/gs, '')
      .replace(/<[^>]+>/g, '')
      .trim();
    if (!visible && !nombrado(m[1])) malos.push(m[0].slice(0, 80));
  }
  return malos;
}

/** Tablas cuyo `<th>` no declara `scope`. */
export function encabezadosSinScope(texto) {
  return (texto.match(/<th\b[^>]*>/g) ?? []).filter((t) => !/\bscope\s*=/.test(t));
}

/**
 * Estados de orden con solo color: un elemento que fija el color por la clase del estado
 * (`[class.estado-…]`/`[attr.data-estado]`) debe llevar un texto del estado al lado.
 */
export function estadosSoloColor(texto) {
  const malos = [];
  for (const m of texto.matchAll(
    /<(span|div|li|td|p)\b([^>]*\[class\.(?:estado|autorizada|rechazada|espera)[^>]*)>([\s\S]*?)<\/\1>/g,
  )) {
    if (!m[3].replace(/<[^>]+>/g, '').trim()) malos.push(m[0].slice(0, 80));
  }
  return malos;
}

/** Cualquier elemento con clase `error-campo` sin `role`. */
export function errorCampoSinRole(texto) {
  return (texto.match(/<[a-z-]+\b[^>]*\bclass="[^"]*\berror-campo\b[^"]*"[^>]*>/g) ?? []).filter(
    (t) => !/\brole\s*=/.test(t),
  );
}

export function plantillasTaller() {
  return archivosDe(['aplicacion/src/app/taller'], ['.ts']).filter((p) =>
    p.texto.includes('template'),
  );
}

describe('Accesibilidad de las pantallas del taller (IT-670)', () => {
  const plantillas = plantillasTaller();

  it('hay plantillas del taller que revisar', () => {
    expect(plantillas.length).toBeGreaterThan(10);
  });

  for (const p of plantillas) {
    it(`${p.ruta}: campos con etiqueta, botones con nombre, th con scope, estados con texto`, () => {
      expect(camposSinEtiqueta(p.texto)).toEqual([]);
      expect(botonesSinNombre(p.texto)).toEqual([]);
      expect(encabezadosSinScope(p.texto)).toEqual([]);
      expect(estadosSoloColor(p.texto)).toEqual([]);
    });
  }

  it('el detector de error-campo marca cualquier variante sin role', () => {
    expect(errorCampoSinRole('<p class="error-campo" data-x>{{ m }}</p>')).toHaveLength(1);
    expect(errorCampoSinRole('<p class="error-campo" role="alert">{{ m }}</p>')).toHaveLength(0);
  });

  it('los detectores marcan lo que se quitó', () => {
    expect(camposSinEtiqueta('<input type="text" />')).toHaveLength(1);
    expect(camposSinEtiqueta('<label>X <input type="text" /></label>')).toHaveLength(0);
    expect(camposSinEtiqueta('<input aria-label="X" />')).toHaveLength(0);
    expect(botonesSinNombre('<button uiBoton><svg [lucideIcon]="i"></svg></button>')).toHaveLength(
      1,
    );
    expect(
      botonesSinNombre('<button aria-label="Cerrar"><svg [lucideIcon]="i"></svg></button>'),
    ).toHaveLength(0);
    expect(botonesSinNombre('<button>Guardar</button>')).toHaveLength(0);
    expect(encabezadosSinScope('<th>A</th>')).toHaveLength(1);
    expect(encabezadosSinScope('<th scope="col">A</th>')).toHaveLength(0);
    expect(estadosSoloColor('<span [class.estado-autorizada]="x"></span>')).toHaveLength(1);
    expect(estadosSoloColor('<span [class.estado-autorizada]="x">Autorizada</span>')).toHaveLength(
      0,
    );
  });

  it('todo mensaje de error de campo se anuncia (role alert)', () => {
    for (const p of plantillas) expect(errorCampoSinRole(p.texto), p.ruta).toEqual([]);
  });

  it('la firma en pantalla enfoca al abrir, cierra con Esc y devuelve el foco al disparador', () => {
    const f = plantillas.find((x) => x.ruta.endsWith('firma-pantalla.ts')).texto;
    expect(f).toMatch(/\(keydown\.escape\)/);
    expect(f).toMatch(/c\.focus\(\)/);
    expect(f).toMatch(/ngOnDestroy[\s\S]*disparador[\s\S]*\.focus\(\)/);
  });

  it('las pantallas con cambio de estado o fallo anuncian con aria-live o role status/alert', () => {
    const conAnuncio = (n) => {
      const p = plantillas.find((x) => x.ruta.endsWith(n));
      return /aria-live|role="(?:status|alert)"|<ui-aviso\s+tono="peligro"/.test(p.texto);
    };
    for (const n of ['tablero.ts', 'presupuesto.ts', 'surtido.ts', 'cierre.ts', 'recepcion.ts']) {
      expect(conAnuncio(n), n).toBe(true);
    }
  });
});
