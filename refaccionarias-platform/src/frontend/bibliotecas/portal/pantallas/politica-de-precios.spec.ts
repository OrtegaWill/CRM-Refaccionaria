import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  TestRequest,
  provideHttpClientTesting,
} from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import type {
  CategoriaDePrecio,
  ListaDePrecio,
  PoliticaDePrecioSucursal,
  PrecioDeSucursalConocido,
  PrecioFueraDePolitica,
} from '../politica-de-precios.tipos';
import { rutasDelPortal } from '../portal.rutas';
import { PoliticaDePreciosDelPortal, aFechaIso, leerPorcentaje } from './politica-de-precios';

const P = '/api/v1/portal';
const POL = `${P}/cat/politicas-precio-sucursal`;
const PRE = `${P}/cat/precios-sucursal`;

const politica = (mas: Partial<PoliticaDePrecioSucursal> = {}): PoliticaDePrecioSucursal => ({
  id: 'pol-1',
  listaPrecioId: 'lis-1',
  categoriaId: null,
  variacionMinPct: -5,
  variacionMaxPct: 10,
  activa: true,
  vigenteDesde: '2026-12-01T12:00:00Z',
  version: 4,
  ...mas,
});
const LISTAS: ListaDePrecio[] = [{ id: 'lis-1', nombre: 'Mostrador ficticio', activa: true }];
const CATEGORIAS: CategoriaDePrecio[] = [
  { id: 'cat-1', nombre: 'Frenos ficticios', padreId: null },
];
const CONOCIDO: PrecioDeSucursalConocido = {
  id: 'pre-1',
  sucursalId: 'suc-1',
  conceptoId: 'con-1',
  listaPrecioId: 'lis-1',
  importe: 410.5,
  vigenteDesde: '2026-12-10T12:00:00Z',
  vigenteHasta: null,
  estado: 'activo',
  motivo: 'Ajuste ficticio',
  concepto: { codigo: 'FIC-001', nombre: 'Pieza ficticia' },
  conocidoEn: '2026-12-11T09:30:00Z',
};
const fuera = (
  id: string,
  motivo: string,
  mas: Partial<PrecioFueraDePolitica> = {},
): PrecioFueraDePolitica => ({
  id,
  conceptoId: 'con-' + id,
  listaPrecioId: 'lis-1',
  importe: 999,
  vigenteDesde: '2026-12-10T12:00:00Z',
  vigenteHasta: null,
  evaluadoEn: '2026-12-15T12:00:00Z',
  precioEmpresa: null,
  rango: null,
  motivo,
  concepto: { codigo: 'FIC-' + id, nombre: 'Pieza ' + id },
  ...mas,
});
const pagina = <T>(datos: T[], total = datos.length) => ({ datos, pagina: 1, tamano: 25, total });
const error = (estado: number, codigo: string | null, mas: object = {}) => ({
  status: estado,
  statusText: 'x',
  cuerpo: { codigo, mensaje: 'Texto ficticio del servidor.', ...mas },
});

async function montar(
  politicas: PoliticaDePrecioSucursal[] = [politica()],
  segundaEmpresa = false,
) {
  TestBed.configureTestingModule({
    providers: [provideHttpClient(), provideHttpClientTesting()],
  });
  const ctl = TestBed.inject(HttpTestingController);
  const fixture = TestBed.createComponent(PoliticaDePreciosDelPortal);
  document.body.appendChild(fixture.nativeElement);
  const raiz = (): HTMLElement => fixture.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      fixture.detectChanges();
    }
    await fixture.whenStable();
  };
  const q = <T extends HTMLElement>(sel: string) => raiz().querySelector<T>(sel);
  const pulsar = async (sel: string) => {
    q(sel)!.click();
    await listo();
  };
  const escribir = async (sel: string, valor: string) => {
    const i = q<HTMLInputElement>(`${sel} input`)!;
    i.value = valor;
    i.dispatchEvent(new Event('input'));
    await listo();
  };
  const elegir = async (id: string, valor: string) => {
    const s = q<HTMLSelectElement>(`#${id}`)!;
    s.value = valor;
    s.dispatchEvent(new Event('change'));
    await listo();
  };
  const unaPut = () => ctl.expectOne((p) => p.url === POL && p.method === 'PUT');
  const unaLista = () => ctl.expectOne((p) => p.url === POL && p.method === 'GET');
  const lecturas = () => ctl.match((p) => p.url === POL && p.method === 'GET');
  const foco = () => document.activeElement;
  const responder = (r: TestRequest, e: ReturnType<typeof error>) =>
    r.flush(e.cuerpo, { status: e.status, statusText: e.statusText });
  fixture.detectChanges();
  await listo();
  ctl.expectOne(`${P}/empresas`).flush({
    elementos: [
      {
        id: 'emp-1',
        organizacionId: 'o',
        razonSocial: 'Empresa Ficticia',
        identificadorFiscal: 'X',
        moneda: 'MXN',
        zonaHoraria: 'z',
        preciosConImpuesto: false,
        activo: true,
        version: 1,
      },
      ...(segundaEmpresa
        ? [
            {
              id: 'emp-2',
              organizacionId: 'o',
              razonSocial: 'Empresa Ficticia Dos',
              identificadorFiscal: 'Y',
              moneda: 'MXN',
              zonaHoraria: 'z',
              preciosConImpuesto: false,
              activo: true,
              version: 1,
            },
          ]
        : []),
    ],
  });
  await listo();
  ctl.expectOne((p) => p.url === `${P}/cat/listas-precio`).flush({ datos: LISTAS });
  ctl.expectOne((p) => p.url === `${P}/cat/categorias`).flush({ datos: CATEGORIAS });
  ctl
    .expectOne((p) => p.url === `${P}/sucursales`)
    .flush({
      elementos: [
        {
          id: 'suc-1',
          empresaId: 'emp-1',
          codigo: 'N',
          nombre: 'Norte Ficticia',
          estado: 'activa',
          version: 1,
          zonaHoraria: null,
          zonaEfectiva: null,
        },
      ],
    });
  const l = unaLista();
  expect(l.request.params.get('empresaId')).toBe('emp-1');
  l.flush(pagina(politicas));
  await listo();
  return {
    ctl,
    raiz,
    listo,
    q,
    pulsar,
    escribir,
    elegir,
    unaPut,
    unaLista,
    lecturas,
    foco,
    responder,
    fixture,
  };
}

afterEach(() => {
  document.body.querySelectorAll('app-portal-politica-de-precios').forEach((e) => e.remove());
});

describe('Portal: política de precios (IT-708; SPEC-CAT-002 §5 y §6; SPEC-SYN-003 §6)', () => {
  it('ruta con guardia de sesión completa y carga diferida', async () => {
    const hijas = rutasDelPortal.flatMap((r) => r.children ?? [r]);
    const ruta = hijas.find((r) => r.path === 'politica-de-precios')!;
    expect(ruta.canActivate?.length).toBe(1);
    expect(ruta.title).toBe('Política de precios');
    expect(await ruta.loadComponent!()).toBe(PoliticaDePreciosDelPortal);
  });

  it('lectores: porcentaje con signo sin coma; fecha local a ISO', () => {
    expect(leerPorcentaje('-7.5')).toBe(-7.5);
    expect(leerPorcentaje('1,5')).toBeNull();
    expect(leerPorcentaje('12.34567')).toBeNull();
    expect(leerPorcentaje('')).toBeNull();
    expect(aFechaIso('2026-02-30')).toBeNull();
    expect(aFechaIso('2026-12-20 10:30')).toBe(new Date(2026, 11, 20, 10, 30).toISOString());
  });

  it('mutación 5: tabla con nombres de lista y categoría, no identificadores; texto del borrador; axe', async () => {
    const m = await montar([
      politica(),
      politica({ id: 'pol-2', categoriaId: 'cat-1', activa: false }),
    ]);
    const texto = m.raiz().textContent ?? '';
    expect(texto).toContain(
      'Los cambios quedan en el borrador; llegan a las sucursales cuando se publique una versión',
    );
    expect(texto).toContain('la de la categoría gana');
    const filas = m.raiz().querySelectorAll('[data-politica]');
    expect(filas.length).toBe(2);
    expect(filas[0].textContent).toContain('Mostrador ficticio');
    expect(filas[0].textContent).toContain('Toda la lista');
    expect(filas[0].textContent).toContain('-5 %');
    expect(filas[0].textContent).toContain('10 %');
    expect(filas[1].textContent).toContain('Frenos ficticios');
    expect(filas[1].textContent).toContain('Inactiva');
    expect(texto).not.toContain('lis-1');
    expect(texto).not.toContain('cat-1');
    expect(texto.toLowerCase()).not.toContain('costo');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.ctl.verify();
  });

  it('mutación 1: el alta abre sin mínimo ni máximo y sin ellos no envía; error en su campo y foco', async () => {
    const m = await montar();
    await m.pulsar('[data-nueva]');
    expect(m.foco()).toBe(m.q('[data-campo-lista]'));
    expect(m.q<HTMLInputElement>('[data-campo-minimo] input')!.value).toBe('');
    expect(m.q<HTMLInputElement>('[data-campo-maximo] input')!.value).toBe('');
    await m.elegir('portal-politica-lista', 'lis-1');
    await m.pulsar('[data-guardar]');
    m.ctl.expectNone((p) => p.method === 'PUT');
    expect(m.q('[data-campo-minimo]')!.textContent).toContain('no hay valor por omisión');
    expect(m.q('[data-campo-maximo]')!.textContent).toContain('no hay valor por omisión');
    expect(m.foco()).toBe(m.q('[data-campo-minimo] input'));
    expect(m.raiz().textContent!.toLowerCase()).not.toContain('costo');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mínimo mayor que el máximo, «1,5» y bajo -100: error sin enviar', async () => {
    const m = await montar();
    await m.pulsar('[data-nueva]');
    await m.elegir('portal-politica-lista', 'lis-1');
    await m.escribir('[data-campo-minimo]', '12');
    await m.escribir('[data-campo-maximo]', '11.9999');
    await m.pulsar('[data-guardar]');
    expect(m.q('[data-campo-minimo]')!.textContent).toContain('no puede pasar de la máxima');
    await m.escribir('[data-campo-minimo]', '1,5');
    await m.pulsar('[data-guardar]');
    expect(m.q('[data-campo-minimo]')!.textContent).toContain('punto decimal');
    await m.escribir('[data-campo-minimo]', '-100.5');
    await m.pulsar('[data-guardar]');
    expect(m.q('[data-campo-minimo]')!.textContent).toContain('-100');
    m.ctl.expectNone((p) => p.method === 'PUT');
  });

  it('alta: cuerpo exacto sin version (mínimo igual al máximo con otra escritura pasa); relee y devuelve el foco', async () => {
    const m = await montar();
    await m.pulsar('[data-nueva]');
    await m.elegir('portal-politica-lista', 'lis-1');
    await m.elegir('portal-politica-categoria', 'cat-1');
    await m.escribir('[data-campo-minimo]', '0.3');
    await m.escribir('[data-campo-maximo]', '0.3000');
    await m.escribir('[data-campo-desde]', '2027-01-02 08:00');
    await m.pulsar('[data-guardar]');
    const put = m.unaPut();
    expect(put.request.params.get('empresaId')).toBe('emp-1');
    expect(put.request.body).toEqual({
      listaPrecioId: 'lis-1',
      categoriaId: 'cat-1',
      variacionMinPct: 0.3,
      variacionMaxPct: 0.3,
      activa: true,
      vigenteDesde: new Date(2027, 0, 2, 8, 0).toISOString(),
    });
    put.flush(politica({ id: 'pol-9', categoriaId: 'cat-1', version: 1 }));
    await m.listo();
    m.unaLista().flush(pagina([politica()]));
    await m.listo();
    expect(m.q('[data-formulario]')).toBeNull();
    expect(m.q('[data-guardada]')).not.toBeNull();
    expect(m.foco()).toBe(m.q('[data-nueva]'));
  });

  it('mutación 2: el cambio manda version, la llave y solo lo que cambió', async () => {
    const m = await montar([politica({ categoriaId: 'cat-1' })]);
    await m.pulsar('[data-cambiar]');
    expect(m.foco()).toBe(m.q('[data-campo-minimo] input'));
    await m.pulsar('[data-guardar]');
    m.ctl.expectNone((p) => p.method === 'PUT');
    expect(m.q('[data-aviso-formulario]')!.textContent).toContain('No hay cambios');
    await m.escribir('[data-campo-maximo]', '15.25');
    await m.pulsar('[data-guardar]');
    const put = m.unaPut();
    expect(put.request.body).toEqual({
      listaPrecioId: 'lis-1',
      categoriaId: 'cat-1',
      version: 4,
      variacionMaxPct: 15.25,
    });
    put.flush(politica({ categoriaId: 'cat-1', variacionMaxPct: 15.25, version: 5 }));
    await m.listo();
    m.unaLista().flush(pagina([politica({ categoriaId: 'cat-1', version: 5 })]));
    await m.listo();
    expect(m.foco()).toBe(m.q('[data-cambiar]'));
  });

  it('A y B a la vez: el 409 no reenvía, relee la fila, avisa y guarda después con la versión nueva', async () => {
    const m = await montar();
    await m.pulsar('[data-cambiar]');
    await m.escribir('[data-campo-minimo]', '-3');
    await m.pulsar('[data-guardar]');
    m.responder(m.unaPut(), error(409, 'core.version_obsoleta'));
    await m.listo();
    const lecturas = m.lecturas();
    expect(lecturas.length).toBe(2);
    expect(lecturas[1].request.params.get('listaPrecioId')).toBe('lis-1');
    for (const l of lecturas) l.flush(pagina([politica({ variacionMaxPct: 20, version: 5 })]));
    await m.listo();
    m.ctl.expectNone((p) => p.method === 'PUT');
    const aviso = m.q('[data-aviso-formulario]')!.textContent!;
    expect(aviso).toContain('Otra persona');
    expect(aviso).toContain('máximo 20 %');
    expect(m.q<HTMLInputElement>('[data-campo-minimo] input')!.value).toBe('-3');
    await m.pulsar('[data-guardar]');
    expect(m.unaPut().request.body).toEqual({
      listaPrecioId: 'lis-1',
      version: 5,
      variacionMinPct: -3,
      variacionMaxPct: 10,
    });
  });

  it('alta sin respuesta: lista y categoría también quedan congeladas y se repite el mismo cuerpo', async () => {
    const m = await montar();
    await m.pulsar('[data-nueva]');
    await m.elegir('portal-politica-lista', 'lis-1');
    await m.elegir('portal-politica-categoria', 'cat-1');
    await m.escribir('[data-campo-minimo]', '-4');
    await m.escribir('[data-campo-maximo]', '6');
    await m.pulsar('[data-guardar]');
    const primero = m.unaPut();
    const cuerpo = primero.request.body;
    primero.error(new ProgressEvent('error'));
    await m.listo();
    expect(m.q<HTMLSelectElement>('#portal-politica-lista')!.disabled).toBe(true);
    expect(m.q<HTMLSelectElement>('#portal-politica-categoria')!.disabled).toBe(true);
    await m.pulsar('[data-guardar]');
    expect(m.unaPut().request.body).toEqual(cuerpo);
  });

  it('respuesta perdida de algo que sí se guardó: congela, repite igual y el 409 relee', async () => {
    const m = await montar();
    await m.pulsar('[data-cambiar]');
    await m.escribir('[data-campo-minimo]', '-2');
    await m.pulsar('[data-guardar]');
    m.unaPut().error(new ProgressEvent('error'));
    await m.listo();
    expect(m.q('[data-aviso-formulario]')!.textContent).toContain('No se confirmó');
    expect(m.q<HTMLInputElement>('[data-campo-minimo] input')!.disabled).toBe(true);
    await m.pulsar('[data-guardar]');
    const repetida = m.unaPut();
    expect(repetida.request.body).toEqual({
      listaPrecioId: 'lis-1',
      version: 4,
      variacionMinPct: -2,
    });
    m.responder(repetida, error(409, 'core.version_obsoleta'));
    await m.listo();
    for (const l of m.lecturas()) l.flush(pagina([politica({ variacionMinPct: -2, version: 5 })]));
    await m.listo();
    expect(m.q('[data-aviso-formulario]')!.textContent).toContain('mínimo -2 %');
    expect(m.q<HTMLInputElement>('[data-campo-minimo] input')!.disabled).toBe(false);
  });

  it('422 del servidor: el detalle va a su campo', async () => {
    const m = await montar();
    await m.pulsar('[data-cambiar]');
    await m.escribir('[data-campo-desde]', '2027-03-01');
    await m.pulsar('[data-guardar]');
    m.responder(
      m.unaPut(),
      error(422, 'core.datos_invalidos', {
        detalle: [
          { campo: 'vigenteDesde', mensaje: 'Una política que ya rige no se programa a futuro.' },
        ],
      }),
    );
    await m.listo();
    expect(m.q('[data-campo-desde]')!.textContent).toContain('no se programa a futuro');
    expect(m.foco()).toBe(m.q('[data-campo-desde] input'));
  });

  it('403 al guardar: solo lectura con aviso, sin botones de escritura', async () => {
    const m = await montar();
    await m.pulsar('[data-cambiar]');
    await m.escribir('[data-campo-minimo]', '-1');
    await m.pulsar('[data-guardar]');
    m.responder(m.unaPut(), error(403, 'core.permiso.denegado'));
    await m.listo();
    expect(m.q('[data-solo-lectura]')!.textContent).toContain('solo lectura');
    expect(m.q('[data-formulario]')).toBeNull();
    expect(m.q('[data-nueva]')).toBeNull();
    expect(m.q('[data-cambiar]')).toBeNull();
    expect(m.raiz().querySelectorAll('[data-politica]').length).toBe(1);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('mutación 4: un 403 al leer no es una lista vacía', async () => {
    const m = await montar();
    await m.pulsar('[data-actualizar]');
    m.responder(m.unaLista(), error(403, 'core.permiso.denegado'));
    await m.listo();
    expect(m.q('[data-vacio]')).toBeNull();
    expect(m.raiz().textContent).toContain('No tienes permiso para ver esta lista');
  });

  it('Escape cierra el formulario y el foco vuelve a «Cambiar»; las flechas cambian de pestaña', async () => {
    const m = await montar();
    await m.pulsar('[data-cambiar]');
    m.q('[data-formulario]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await m.listo();
    expect(m.q('[data-formulario]')).toBeNull();
    expect(m.foco()).toBe(m.q('[data-cambiar]'));
    const tab = m.raiz().querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')!;
    tab.focus();
    tab.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    await m.listo();
    expect(m.q('[data-seccion-precios]')).not.toBeNull();
    expect(m.foco()?.textContent).toContain('Precios de sucursal');
    const panel = m.q('[role="tabpanel"]')!;
    expect(panel.getAttribute('aria-labelledby')).toBe(m.foco()!.id);
    expect(m.foco()!.getAttribute('aria-selected')).toBe('true');
    expect(m.foco()!.getAttribute('tabindex')).toBe('0');
    m.foco()!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', bubbles: true }));
    await m.listo();
    expect(m.q('[data-seccion-politica]')).not.toBeNull();
    expect(m.foco()?.textContent).toContain('Política');
  });

  it('mutaciones 3 y 6: precios de sucursal sin sucursal no piden; conocido el …; sin botones de escritura', async () => {
    const m = await montar();
    m.raiz().querySelectorAll<HTMLElement>('[role="tab"]')[1].click();
    await m.listo();
    expect(m.q('[data-sin-sucursal]')).not.toBeNull();
    await m.pulsar('[data-solo-fuera]');
    m.ctl.expectNone((p) => p.url === PRE);
    await m.pulsar('[data-solo-fuera]');
    await m.elegir('portal-politica-sucursal', 'suc-1');
    const r = m.ctl.expectOne((p) => p.url === PRE);
    expect(r.request.params.get('sucursalId')).toBe('suc-1');
    expect(r.request.params.has('fueraDePolitica')).toBe(false);
    r.flush(pagina([CONOCIDO]));
    await m.listo();
    const fila = m.q('[data-precio]')!;
    expect(fila.textContent).toContain('FIC-001 · Pieza ficticia');
    expect(fila.textContent).toContain('Mostrador ficticio');
    expect(fila.textContent).toContain('410.50');
    expect(m.q('[data-conocido]')!.textContent).toContain('conocido el 11/12/26');
    const botones = Array.from(m.q('[data-seccion-precios]')!.querySelectorAll('button')).map((b) =>
      b.textContent!.trim(),
    );
    expect(botones).toEqual(['Anterior', 'Siguiente']);
    expect(m.raiz().textContent!.toLowerCase()).not.toContain('costo');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.elegir('portal-politica-sucursal', '');
    m.ctl.expectNone((p) => p.url === PRE);
  });

  it('solo fuera de política: los tres motivos en texto y el rango', async () => {
    const m = await montar();
    m.raiz().querySelectorAll<HTMLElement>('[role="tab"]')[1].click();
    await m.listo();
    await m.elegir('portal-politica-sucursal', 'suc-1');
    m.ctl.expectOne((p) => p.url === PRE).flush(pagina([]));
    await m.listo();
    await m.pulsar('[data-solo-fuera]');
    const r = m.ctl.expectOne((p) => p.url === PRE);
    expect(r.request.params.get('fueraDePolitica')).toBe('true');
    r.flush(
      pagina([
        fuera('a', 'sinPolitica'),
        fuera('b', 'sinPrecioEmpresa'),
        fuera('c', 'fueraDeRango', { precioEmpresa: 500, rango: { minimo: 450, maximo: 560 } }),
      ]),
    );
    await m.listo();
    const motivos = Array.from(m.raiz().querySelectorAll('[data-motivo]')).map((e) =>
      e.textContent!.trim(),
    );
    expect(motivos).toEqual([
      'Sin política de la empresa para esta lista',
      'Sin precio de la empresa del que sacar el rango',
      'Fuera del rango de la política',
    ]);
    expect(m.q('[data-rango]')!.textContent).toContain('450.00');
    expect(m.q('[data-rango]')!.textContent).toContain('560.00');
    expect(m.raiz().textContent).not.toContain('sinPolitica');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('403 en precios de sucursal: aviso de permiso, no vacío', async () => {
    const m = await montar();
    m.raiz().querySelectorAll<HTMLElement>('[role="tab"]')[1].click();
    await m.listo();
    await m.elegir('portal-politica-sucursal', 'suc-1');
    m.responder(
      m.ctl.expectOne((p) => p.url === PRE),
      error(403, 'core.permiso.denegado'),
    );
    await m.listo();
    expect(m.raiz().textContent).toContain('No tienes permiso para ver esta lista');
    expect(m.raiz().textContent).not.toContain('no tiene precios propios');
  });

  it('IT746_4: 403 en la empresa 1 deja solo lectura; la empresa 2 vuelve a escribir; su 403 vuelve a dejarla', async () => {
    const m = await montar([politica()], true);
    await m.pulsar('[data-cambiar]');
    await m.escribir('[data-campo-minimo]', '-1');
    await m.pulsar('[data-guardar]');
    m.responder(m.unaPut(), error(403, 'core.permiso.denegado'));
    await m.listo();
    expect(m.q('[data-solo-lectura]')).not.toBeNull();
    expect(m.q('[data-cambiar]')).toBeNull();

    await m.elegir('portal-politica-empresa', 'emp-2');
    expect(m.q('[data-solo-lectura]')).toBeNull();
    m.unaLista().flush(pagina([politica()]));
    await m.listo();
    expect(m.q('[data-cambiar]')).not.toBeNull();

    await m.pulsar('[data-cambiar]');
    await m.escribir('[data-campo-minimo]', '-1');
    await m.pulsar('[data-guardar]');
    m.responder(m.unaPut(), error(403, 'core.permiso.denegado'));
    await m.listo();
    expect(m.q('[data-solo-lectura]')).not.toBeNull();
    expect(m.q('[data-cambiar]')).toBeNull();
  });
});
