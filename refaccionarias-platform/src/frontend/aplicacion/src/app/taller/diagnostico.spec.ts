import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { Diagnostico } from './diagnostico';

const URL = `${TAL}/ordenes/o-1/hallazgos`;
const HALLAZGO = {
  id: 'h-1',
  ordenId: 'o-1',
  numero: 1,
  descripcion: 'Balatas gastadas',
  gravedad: 'alta',
  clase: 'necesario',
  origen: 'diagnostico',
  estado: 'abierto',
  motivoDescarte: null,
  creadoEn: '2026-12-12T10:00:00Z',
  version: 1,
};

async function montar(
  lista: object[] = [HALLAZGO],
  permisos = ['tal.orden.consultar', 'tal.diagnostico.registrar'],
  estado = 'enDiagnostico',
) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(Diagnostico);
  f.componentRef.setInput('orden', { ...ORDEN, estado });
  const versiones: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => versiones.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(URL).flush({ elementos: lista });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, versiones };
}

async function capturar(m: Awaited<ReturnType<typeof montar>>) {
  boton(m.el, 'Agregar hallazgo')!.click();
  await asentar(m.f);
  escribir(m.el.querySelector('#descripcion-hallazgo'), 'Fuga en la manguera');
  boton(m.el, 'Media')!.click();
  boton(m.el, 'Recomendación')!.click();
  await asentar(m.f);
  m.el.querySelector<HTMLButtonElement>('[data-guardar-hallazgo]')!.click();
  await asentar(m.f);
}

describe('Diagnóstico (IT-534; SPEC-TAL-002 §6.1 puntos 4 y 7; AC-TAL-04)', () => {
  afterEach(() => limpiar());

  it('tarjetas con gravedad y clase en texto, sin importes; sin hallazgos dice qué hacer', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Gravedad alta');
    expect(m.el.textContent).toContain('Necesario');
    expect(m.el.textContent).toContain('Balatas gastadas');
    expect(m.el.textContent).not.toContain('$');
    expect(await violacionesAxe(m.el)).toEqual([]);
    limpiar();
    TestBed.resetTestingModule();
    const v = await montar([]);
    expect(v.el.textContent).toContain('Todavía no hay hallazgos');
  });

  it('cuerpo exacto al agregar; avisa la versión, relee y abre las fotografías', async () => {
    const m = await montar([]);
    await capturar(m);
    const r = m.ctl.expectOne(URL);
    expect(r.request.method).toBe('POST');
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      hallazgoId: cuerpo['hallazgoId'],
      descripcion: 'Fuga en la manguera',
      gravedad: 'media',
      clase: 'recomendacion',
      version: 1,
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush({ hallazgo: HALLAZGO, ordenVersion: 2 }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ elementos: [{ ...HALLAZGO, id: cuerpo['hallazgoId'] }] });
    await asentar(m.f);
    expect(m.versiones).toEqual([2]);
    const archivos = m.ctl.expectOne((q) => q.url.endsWith('/core/archivos'));
    expect(archivos.request.params.get('entidad')).toBe('tal_hallazgo');
    expect(archivos.request.params.get('entidadId')).toBe(cuerpo['hallazgoId']);
    archivos.flush([]);
    await asentar(m.f);
    expect(m.el.querySelector('[data-fotos]')).not.toBeNull();
  });

  it('descartar pide motivo y manda el cuerpo exacto', async () => {
    const m = await montar();
    boton(m.el, 'Descartar')!.click();
    await asentar(m.f);
    const confirmar = () =>
      m.el.querySelector<HTMLButtonElement>('[data-confirmar-descarte]') as HTMLButtonElement;
    expect(confirmar().disabled).toBe(true);
    escribir(m.el.querySelector('#motivo-descarte'), 'No aplica');
    await asentar(m.f);
    confirmar().click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${URL}/h-1/descartar`);
    expect(r.request.body).toEqual({ motivo: 'No aplica', version: 1 });
    r.flush({ hallazgo: HALLAZGO, ordenVersion: 2 });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ elementos: [] });
  });

  it('respuesta perdida: el envío se repite igual, con la misma clave', async () => {
    const m = await montar([]);
    await capturar(m);
    const primero = m.ctl.expectOne(URL);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(m.el.querySelector<HTMLButtonElement>('[data-guardar-hallazgo]')!.disabled).toBe(true);
    m.el.querySelector<HTMLButtonElement>('[data-repetir-envio]')!.click();
    await asentar(m.f);
    const segundo = m.ctl.expectOne(URL);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segundo.request.body).toEqual(primero.request.body);
  });

  it('sin permiso o en un estado que no admite hallazgos, no hay acciones', async () => {
    const m = await montar([HALLAZGO], ['tal.orden.consultar']);
    expect(boton(m.el, 'Agregar hallazgo')).toBeNull();
    expect(boton(m.el, 'Descartar')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const r = await montar([], ['tal.orden.consultar', 'tal.diagnostico.registrar'], 'rechazada');
    expect(boton(r.el, 'Agregar hallazgo')).toBeNull();
  });

  it('el error al leer se enseña con «Reintentar»', async () => {
    const ctl = configurarTaller();
    await conSesion(ctl, permisosTal('tal.orden.consultar'));
    const f = TestBed.createComponent(Diagnostico);
    f.componentRef.setInput('orden', ORDEN);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(URL).flush(null, { status: 500, statusText: 'x' });
    await asentar(f);
    (f.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[data-reintentar]')!.click();
    ctl.expectOne(URL).flush({ elementos: [] });
  });
});
