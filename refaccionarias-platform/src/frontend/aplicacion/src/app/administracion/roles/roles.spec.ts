import { FilasServicio } from '@ui/pesados';
import { TestBed } from '@angular/core/testing';
import { Rol } from '@nucleo/administracion';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  PERMISOS_DE_ADMINISTRACION,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Roles } from './roles';

const LISTA = `${API}/core/roles`;
const SEMILLA: Rol = { id: 'r-1', empresaId: null, nombre: 'Cajero', esSemilla: true, version: 1 };
const PROPIO: Rol = {
  id: 'r-2',
  empresaId: 'e-1',
  nombre: 'Gerente',
  esSemilla: false,
  version: 5,
};
const CATALOGO = [
  { codigo: 'ven.venta.crear', modulo: 'ven', descripcion: 'Crear ventas', admiteLimite: false },
  {
    codigo: 'ven.descuento.autorizar',
    modulo: 'ven',
    descripcion: 'Autorizar descuentos',
    admiteLimite: true,
  },
  {
    codigo: 'core.usuario.administrar',
    modulo: 'core',
    descripcion: 'Administrar usuarios',
    admiteLimite: false,
  },
];

async function montar(permisos = PERMISOS_DE_ADMINISTRACION) {
  const ctl = configurar();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Roles);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function conLista() {
  const m = await montar();
  m.ctl
    .expectOne(`${LISTA}?pagina=1&tamano=50`)
    .flush({ datos: [SEMILLA, PROPIO], pagina: 1, tamano: 50, total: 2 });
  await asentar(m.f);
  return m;
}
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement | null;

/** Abre un rol (o uno nuevo con `null`) y responde catálogo y detalle. */
async function abrir(
  m: Awaited<ReturnType<typeof conLista>>,
  rol: Rol | null,
  permisos: object[] = [],
) {
  boton(
    m.el,
    rol ? (rol.esSemilla ? `Ver el rol ${rol.nombre}` : `Abrir el rol ${rol.nombre}`) : 'Nuevo rol',
  )?.click();
  await asentar(m.f);
  m.ctl.expectOne(`${API}/core/permisos`).flush(CATALOGO);
  if (rol) m.ctl.expectOne(`${LISTA}/${rol.id}`).flush({ ...rol, permisos });
  await asentar(m.f);
}

/** Los cierres de quien descarta. */
const esc = () =>
  panel().dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );
const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const responder = (texto: string) => boton(alerta() as HTMLElement, texto)?.click();

describe('Roles (IT-016, alcance 3; SPEC-CORE-001 §11)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista los roles de la empresa y los semilla, marcados, con ?pagina y ?tamano', async () => {
    const { el } = await conLista();
    expect(el.textContent).toContain('Semilla (plataforma)');
    expect(el.textContent).toContain('De la empresa');
    expect(el.querySelector('[data-resumen]')?.textContent).toContain('2 roles');
  });

  it('D9: la paginación ofrece Primero, Anterior, Siguiente y Último, como el resto de las listas', async () => {
    const { el } = await conLista();
    for (const b of ['data-primero', 'data-anterior', 'data-siguiente', 'data-ultimo'])
      expect(el.querySelector(`[${b}]`), b).not.toBeNull();
  });

  it('sin core.rol.administrar no pide nada', async () => {
    const { f, ctl, el } = await montar([{ permiso: 'core.usuario.administrar', limite: null }]);
    await asentar(f);
    ctl.expectNone((r) => r.url.startsWith(LISTA));
    expect(el.textContent).toContain('No tienes permiso para administrar roles');
  });

  it('el rol semilla es de solo lectura: campos y casillas deshabilitados, sin guardar; ofrece copiarlo', async () => {
    const m = await conLista();
    await abrir(m, SEMILLA, [{ permiso: 'ven.venta.crear', limite: null }]);
    expect(panel().querySelector('[data-solo-lectura]')).not.toBeNull();
    expect(campoPorEtiqueta(panel(), 'Nombre del rol')?.disabled).toBe(true);
    const casillas = Array.from(
      panel().querySelectorAll<HTMLInputElement>('input[type="checkbox"]'),
    );
    expect(casillas.length).toBe(3);
    expect(casillas.every((c) => c.disabled)).toBe(true);
    expect(casillas.find((c) => c.dataset['permiso'] === 'ven.venta.crear')?.checked).toBe(true);
    expect(boton(panel(), 'Guardar cambios')).toBeNull();
    expect(boton(panel(), 'Crear copia')).not.toBeNull();
  });

  it('copiar: POST /roles/{id}/copiar con el nombre y recarga la lista', async () => {
    const m = await conLista();
    await abrir(m, SEMILLA);
    escribir(campoPorEtiqueta(panel(), 'Nombre de la copia'), 'Cajero Centro');
    await asentar(m.f);
    boton(panel(), 'Crear copia')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/r-1/copiar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ nombre: 'Cajero Centro' });
    q.flush(
      { ...SEMILLA, id: 'r-9', nombre: 'Cajero Centro', esSemilla: false, permisos: [] },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [SEMILLA], pagina: 1, tamano: 50, total: 1 });
  });

  it('copiar sin nombre no llama al servidor', async () => {
    const m = await conLista();
    await abrir(m, SEMILLA);
    boton(panel(), 'Crear copia')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST');
    expect(panel().textContent).toContain('Escribe el nombre de la copia.');
  });

  it('alta: POST con nombre y permisos {permiso, limite}; el límite solo se ofrece si el permiso lo admite', async () => {
    const m = await conLista();
    await abrir(m, null);
    const marcar = (codigo: string) => {
      const c = panel().querySelector<HTMLInputElement>(
        `[data-permiso="${codigo}"]`,
      ) as HTMLInputElement;
      c.checked = true;
      c.dispatchEvent(new Event('change', { bubbles: true }));
    };
    marcar('ven.venta.crear');
    marcar('ven.descuento.autorizar');
    await asentar(m.f);
    expect(panel().querySelector('[data-limite="ven.venta.crear"]')).toBeNull();
    escribir(panel().querySelector('[data-limite="ven.descuento.autorizar"]'), '7.5');
    escribir(campoPorEtiqueta(panel(), 'Nombre del rol'), 'Vendedor');
    await asentar(m.f);
    boton(panel(), 'Crear rol')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({
      nombre: 'Vendedor',
      permisos: [
        { permiso: 'ven.venta.crear', limite: null },
        { permiso: 'ven.descuento.autorizar', limite: 7.5 },
      ],
    });
    q.flush({ ...PROPIO, id: 'r-9', permisos: [] }, { status: 201, statusText: 'Created' });
  });

  it('un límite negativo o no numérico no llama al servidor', async () => {
    const m = await conLista();
    await abrir(m, null);
    const c = panel().querySelector<HTMLInputElement>(
      '[data-permiso="ven.descuento.autorizar"]',
    ) as HTMLInputElement;
    c.checked = true;
    c.dispatchEvent(new Event('change', { bubbles: true }));
    await asentar(m.f);
    escribir(panel().querySelector('[data-limite="ven.descuento.autorizar"]'), '-3');
    escribir(campoPorEtiqueta(panel(), 'Nombre del rol'), 'X');
    await asentar(m.f);
    boton(panel(), 'Crear rol')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.method === 'POST');
    expect(panel().textContent).toContain('Un límite debe ser un número');
  });

  it('edición: PUT con nombre, permisos y la versión del rol; 422 de escalada se explica', async () => {
    const m = await conLista();
    await abrir(m, PROPIO, [{ permiso: 'ven.descuento.autorizar', limite: 5 }]);
    expect(
      (panel().querySelector('[data-limite="ven.descuento.autorizar"]') as HTMLInputElement).value,
    ).toBe('5');
    escribir(campoPorEtiqueta(panel(), 'Nombre del rol'), 'Gerente general');
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/r-2`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({
      nombre: 'Gerente general',
      permisos: [{ permiso: 'ven.descuento.autorizar', limite: 5 }],
      version: 5,
    });
    q.flush({ codigo: 'core.rol.escalada_de_permisos' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'No puedes conceder permisos que tú no tienes',
    );
  });

  it('criterio 5: 409 de versión ofrece recargar, no reenvía y recargar solo lee el rol', async () => {
    const m = await conLista();
    await abrir(m, PROPIO, []);
    escribir(campoPorEtiqueta(panel(), 'Nombre del rol'), 'Mío');
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${LISTA}/r-2`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone(`${LISTA}/r-2`);
    boton(panel(), 'Recargar')?.click();
    await asentar(m.f);
    const g = m.ctl.expectOne(`${LISTA}/r-2`);
    expect(g.request.method).toBe('GET');
    g.flush({ ...PROPIO, nombre: 'Del otro', version: 9, permisos: [] });
    await asentar(m.f);
    expect(campoPorEtiqueta(panel(), 'Nombre del rol')?.value).toBe('Del otro');
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${LISTA}/r-2`).request.body.version).toBe(9);
  });

  it('criterio 7: axe sin violaciones en la lista, el panel de solo lectura y el de edición; Alt+N abre el alta', async () => {
    const m = await conLista();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrir(m, SEMILLA, [{ permiso: 'ven.venta.crear', limite: null }]);
    expect(await violacionesAxe(panel())).toEqual([]);
    document.querySelector<HTMLElement>('.ui-panel-lateral [aria-label="Cerrar"]')?.click();
    await asentar(m.f);
    document.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'n', altKey: true, bubbles: true, cancelable: true }),
    );
    await asentar(m.f);
    m.ctl.expectOne(`${API}/core/permisos`).flush(CATALOGO);
    await asentar(m.f);
    expect(panel()?.textContent).toContain('Crear rol');
    expect(await violacionesAxe(panel())).toEqual([]);
    void dialogo;
  });

  it('IT-335, F5: sin cambios Esc cierra; con un permiso marcado pregunta; en vuelo avisa y relee la lista', async () => {
    const m = await conLista();
    await abrir(m, PROPIO);
    esc();
    await asentar(m.f);
    expect(panel()).toBeNull();
    await abrir(m, PROPIO);
    panel().querySelector<HTMLInputElement>('input[type="checkbox"]')?.click();
    await asentar(m.f);
    esc();
    await asentar(m.f);
    expect(alerta()?.textContent).toContain('captura sin guardar');
    responder('Cancelar');
    await asentar(m.f);
    boton(panel(), 'Guardar cambios')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${LISTA}/r-2`);
    esc();
    await asentar(m.f);
    expect(alerta()?.textContent).toContain('puede haber quedado guardado');
    responder('Cerrar sin confirmar');
    await asentar(m.f);
    expect(panel()).toBeNull();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [PROPIO], pagina: 1, tamano: 50, total: 1 });
    q.flush({ ...PROPIO, permisos: [] });
    await asentar(m.f);
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await conLista();
    const el = m.f.nativeElement as HTMLElement;
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=13`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
  });
});
