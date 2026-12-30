// IT-1323: la espera «nada cargando» de `capturaManual` no cuenta lo que queda debajo de un cuadro o de la pantalla de
// bloqueo (`inert` o `aria-hidden="true"`). Las pruebas corren en Node, así que se usa un documento de mentira.
import { describe, expect, it } from 'vitest';
import { nadaCargando } from './captura-manual.mjs';

/** Nodo de mentira con lo que usa `nadaCargando`: atributos, hijos, texto propio, `innerText`, `matches` y `closest`. */
function el(atributos = {}, ...contenido) {
  const nodo = {
    atributos,
    padre: null,
    childNodes: contenido.map((c) =>
      typeof c === 'string' ? { nodeType: 3, textContent: c } : Object.assign(c, { nodeType: 1 }),
    ),
    get children() {
      return this.childNodes.filter((c) => c.nodeType === 1);
    },
    get innerText() {
      return this.childNodes.map((c) => (c.nodeType === 3 ? c.textContent : c.innerText)).join(' ');
    },
    matches(selector) {
      return selector.split(',').some((s) => {
        const [, nombre, valor] = s.match(/^\[([\w-]+)(?:="([^"]*)")?\]$/);
        return (
          nombre in this.atributos && (valor === undefined || this.atributos[nombre] === valor)
        );
      });
    },
    closest(selector) {
      for (let n = this; n; n = n.padre) if (n.matches(selector)) return n;
      return null;
    },
  };
  for (const h of nodo.children) h.padre = nodo;
  return nodo;
}

function documento(body) {
  const todos = (n) => [n, ...n.children.flatMap(todos)];
  return {
    body,
    querySelector: (selector) => todos(body).find((n) => n.matches(selector)) ?? null,
    querySelectorAll: (selector) => todos(body).filter((n) => n.matches(selector)),
  };
}

const cuadro = () => el({ role: 'dialog' }, 'Cambie su contraseña');
const fondo = (atributo) => el(atributo, el({ 'aria-busy': 'true' }, 'Cargando…'));

describe('nadaCargando (IT-1323)', () => {
  it('(a) con el fondo inert en «Cargando» y un cuadro a la vista, no espera', () => {
    expect(nadaCargando(documento(el({}, fondo({ inert: '' }), cuadro())))).toBe(true);
  });

  it('(a) igual con el fondo aria-hidden="true"', () => {
    expect(nadaCargando(documento(el({}, fondo({ 'aria-hidden': 'true' }), cuadro())))).toBe(true);
  });

  it('(b) sin inert ni aria-hidden, el mismo fondo sigue contando como cargando', () => {
    expect(nadaCargando(documento(el({}, fondo({}), cuadro())))).toBe(false);
  });

  it('(b) aria-hidden="false" no oculta nada', () => {
    expect(nadaCargando(documento(el({}, fondo({ 'aria-hidden': 'false' }), cuadro())))).toBe(
      false,
    );
  });

  it('(c) un «Cargando» a la vista fuera del fondo sigue contando', () => {
    const body = el({}, fondo({ inert: '' }), el({ role: 'dialog' }, el({}, 'Cargando…')));
    expect(nadaCargando(documento(body))).toBe(false);
  });

  it('(c) un aria-busy a la vista sin texto sigue contando', () => {
    const body = el(
      {},
      fondo({ inert: '' }),
      el({ role: 'dialog', 'aria-busy': 'true' }, 'Cambie su contraseña'),
    );
    expect(nadaCargando(documento(body))).toBe(false);
  });

  it('el texto propio del elemento cuenta aunque un hijo del fondo también diga «Cargando»', () => {
    const body = el({}, 'Cargando datos', fondo({ inert: '' }));
    expect(nadaCargando(documento(body))).toBe(false);
  });

  it('una página sin nada cargando no espera', () => {
    expect(nadaCargando(documento(el({}, el({}, 'Ventas de hoy'), cuadro())))).toBe(true);
  });

  it('«Cargando» como parte de otra palabra no cuenta, igual que antes', () => {
    expect(nadaCargando(documento(el({}, 'DescargandoX')))).toBe(true);
  });
});
