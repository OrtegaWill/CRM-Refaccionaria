import { TestBed } from '@angular/core/testing';
import { API, asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { configurarTaller, permisosTal } from './ayudas-de-prueba';
import { FaltaConfigurarTaller } from './falta-configurar-taller';

const PARAMETROS = `${API}/core/parametros`;
const AMBOS = ['tal.orden.consultar_todas', 'core.parametro.editar'];
const pag = (datos: object[]) => ({ datos, pagina: 1, tamano: 200, total: datos.length });
const parametro = (codigo: string, valorEfectivo: string) => ({
  codigo,
  modulo: 'tal',
  descripcion: 'x',
  tipo: 'texto',
  nivelesPermitidos: ['empresa'],
  valorPorOmision: '',
  valorEfectivo,
  nivelEfectivo: 'omision',
  valores: [],
});
const ambos = (vigencia: string, manoObra: string) => [
  parametro('tal.presupuesto_vigencia_dias', vigencia),
  parametro('tal.concepto_mano_obra_libre', manoObra),
];

async function montar(permisos: readonly string[] = AMBOS) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(FaltaConfigurarTaller);
  f.detectChanges();
  const el = f.nativeElement as HTMLElement;
  return { f, ctl, el };
}
type M = Awaited<ReturnType<typeof montar>>;

const pedido = (m: M) =>
  m.ctl.expectOne(
    (r) =>
      r.url === PARAMETROS &&
      r.params.get('modulo') === 'tal' &&
      r.params.get('pagina') === '1' &&
      r.params.get('tamano') === '200',
  );
async function responder(m: M, datos: object[]) {
  pedido(m).flush(pag(datos));
  await asentar(m.f);
}
const aviso = (m: M) => m.el.querySelector('[data-falta-configurar-taller]');
const renglones = (m: M) =>
  Array.from(m.el.querySelectorAll('[data-falta]')).map((li) => li.getAttribute('data-falta'));

describe('Aviso «Falta configurar para operar el taller» (IT-1361; SPEC-TAL-002 §Parámetros)', () => {
  afterEach(() => limpiar());

  it('AC-1361-1 y 7: con ambos vacíos, título exacto, dos renglones con enlace y sin nombres internos', async () => {
    const m = await montar();
    await responder(m, ambos('', ''));
    expect(aviso(m)).not.toBeNull();
    expect(m.el.textContent).toContain('Falta configurar para operar el taller');
    expect(renglones(m)).toEqual(['vigencia', 'mano-obra']);
    expect(m.el.querySelector('[data-falta="vigencia"]')!.textContent).toContain(
      'Falta indicar cuántos días vale un presupuesto para el cliente.',
    );
    expect(m.el.querySelector('[data-falta="mano-obra"]')!.textContent).toContain(
      'Falta elegir el concepto con el que se cobra la mano de obra libre.',
    );
    const enlaces = Array.from(m.el.querySelectorAll<HTMLAnchorElement>('[data-falta] a'));
    expect(enlaces.map((a) => a.textContent!.trim())).toEqual([
      'Indicarlo en Parámetros',
      'Elegirlo en Parámetros',
    ]);
    for (const a of enlaces) {
      expect(a.getAttribute('href')).toBe('/administracion/parametros');
      expect(a.tabIndex).toBe(0); // enlace nativo: se llega con Tab
    }
    expect(m.el.textContent).not.toContain('tal.');
    expect(m.el.textContent).not.toContain('presupuesto_vigencia_dias');
    expect(m.el.textContent).not.toContain('concepto_mano_obra_libre');
    expect(m.el.querySelector('[role="alert"]')).toBeNull();
  });

  it('AC-1361-2: con solo la vigencia vacía, solo su renglón', async () => {
    const m = await montar();
    await responder(m, ambos('', 'concepto-1'));
    expect(renglones(m)).toEqual(['vigencia']);
  });

  it('AC-1361-2: con solo la mano de obra vacía, solo su renglón', async () => {
    const m = await montar();
    await responder(m, ambos('15', ''));
    expect(renglones(m)).toEqual(['mano-obra']);
  });

  it('AC-1361-3: con ambos configurados, el aviso no está en el DOM', async () => {
    const m = await montar();
    await responder(m, ambos('15', 'concepto-1'));
    expect(aviso(m)).toBeNull();
  });

  it('AC-1361-4: sin «core.parametro.editar» no pregunta ni avisa', async () => {
    const m = await montar(['tal.orden.consultar_todas']);
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === PARAMETROS);
    expect(aviso(m)).toBeNull();
  });

  it('AC-1361-4: sin «tal.orden.consultar_todas» no pregunta ni avisa', async () => {
    const m = await montar(['core.parametro.editar']);
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === PARAMETROS);
    expect(aviso(m)).toBeNull();
  });

  it('AC-1361-5: si la lectura falla, no avisa', async () => {
    const m = await montar();
    pedido(m).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(aviso(m)).toBeNull();
  });

  it('AC-1361-6: con una relectura ya configurado, el aviso desaparece sin recargar', async () => {
    const m = await montar();
    await responder(m, ambos('', ''));
    expect(aviso(m)).not.toBeNull();
    m.f.componentRef.setInput('relectura', 1);
    m.f.detectChanges();
    await asentar(m.f);
    await responder(m, ambos('15', 'concepto-1'));
    expect(aviso(m)).toBeNull();
  });

  it('una lectura que llega tarde no pisa la más nueva', async () => {
    const m = await montar();
    const vieja = pedido(m);
    m.f.componentRef.setInput('relectura', 1);
    m.f.detectChanges();
    await asentar(m.f);
    const nueva = pedido(m);
    nueva.flush(pag(ambos('15', 'concepto-1')));
    await asentar(m.f);
    vieja.flush(pag(ambos('', '')));
    await asentar(m.f);
    expect(aviso(m)).toBeNull();
  });
});
