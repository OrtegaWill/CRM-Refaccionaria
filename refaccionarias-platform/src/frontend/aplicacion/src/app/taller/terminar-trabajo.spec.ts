import { TestBed } from '@angular/core/testing';
import { CODIFICADOR_DE_FOTOS } from '@nucleo/taller';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, RECEPCION, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { OrdenFicha } from './orden-ficha';

/** Datos ficticios: una orden en proceso con la versión 7. */
const EN_PROCESO = {
  ...ORDEN,
  estado: 'enProceso',
  sinAceptacion: false,
  acciones: [],
  version: 7,
};
const URL = `${TAL}/ordenes/o-1/terminar-trabajo`;
const CON_PERMISO = ['tal.orden.consultar', 'tal.actividad.registrar'];

async function montar(orden: object = EN_PROCESO, permisos = CON_PERMISO) {
  const codificador = {
    decodificar: async () => ({ ancho: 10, alto: 10 }),
    aJpeg: async () => new Blob([new Uint8Array([0xff, 0xd8, 0xff, 0xd9])], { type: 'image/jpeg' }),
  };
  const ctl = configurarTaller('o-1', [{ provide: CODIFICADOR_DE_FOTOS, useValue: codificador }]);
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(OrdenFicha);
  f.detectChanges();
  ctl.expectOne(`${TAL}/ordenes/o-1`).flush(orden);
  await asentar(f);
  ctl.expectOne(`${TAL}/ordenes/o-1/recepcion`).flush(RECEPCION);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const terminar = (el: HTMLElement) =>
  el.querySelector<HTMLButtonElement>('[data-accion="terminarTrabajo"]');
const fallar = (codigo: string, extra: object = {}) => ({
  codigo,
  mensaje: 'Texto del servidor',
  ...extra,
});

describe('Terminar el trabajo (IT-601; SPEC-TAL-003 §6.1 punto 8, transición 12)', () => {
  afterEach(() => limpiar());

  it('AC-TAL-003-12: en proceso y con tal.actividad.registrar manda { version } con clave y la orden pasa a calidad', async () => {
    const m = await montar();
    const b = terminar(m.el)!;
    expect(b.textContent?.trim()).toBe('Terminar el trabajo');
    expect(b.disabled).toBe(false);
    b.click();
    await asentar(m.f);
    const req = m.ctl.expectOne(URL);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ version: 7 });
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    req.flush({
      lineas: [{ lineaId: 'l-1', estado: 'realizada' }],
      estadoOrden: 'enControlCalidad',
      version: 8,
    });
    await asentar(m.f);
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1`)
      .flush({ ...EN_PROCESO, estado: 'enControlCalidad', version: 8 });
    await asentar(m.f);
    await new Promise((r) => setTimeout(r));
    const aviso = m.el.querySelector<HTMLElement>('[data-trabajo-terminado]')!;
    expect(aviso.textContent).toContain('pasó a control de calidad');
    expect(document.activeElement).toBe(aviso);
    expect(terminar(m.el)).toBeNull();
    expect(m.el.textContent).toContain('En control de calidad');
    m.ctl.verify();
  });

  it('sin tal.actividad.registrar el botón no aparece (CP-permiso)', async () => {
    const m = await montar(EN_PROCESO, ['tal.orden.consultar']);
    expect(terminar(m.el)).toBeNull();
  });

  it('fuera de «En proceso» no aparece, y si el servidor ya lo manda en `acciones` sale una sola vez', async () => {
    const a = await montar({ ...EN_PROCESO, estado: 'enEsperaRefaccion' });
    expect(terminar(a.el)).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar({ ...EN_PROCESO, acciones: ['terminarTrabajo'] });
    expect(b.el.querySelectorAll('[data-accion="terminarTrabajo"]').length).toBe(1);
  });

  it('422 tal.orden.trabajo_incompleto: enseña todas las faltas en español y vuelve a leer la orden', async () => {
    const m = await montar();
    terminar(m.el)!.click();
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(
      fallar('tal.orden.trabajo_incompleto', {
        detalle: [
          { condicion: 'actividades-abiertas', lineas: null, actividades: ['a-1', 'a-2'] },
          { condicion: 'mano-obra-sin-realizar', lineas: ['l-1'], actividades: null },
          { condicion: 'refaccion-pendiente', lineas: ['l-2', 'l-3'], actividades: null },
          { condicion: 'complementario-pendiente', lineas: null, actividades: null },
        ],
      }),
      { status: 422, statusText: 'Unprocessable' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1`).flush(EN_PROCESO);
    await asentar(m.f);
    const error = m.el.querySelector('[data-error-terminar]')!;
    expect(error.textContent).toContain('El trabajo no se puede terminar todavía');
    const faltas = Array.from(error.querySelectorAll('li')).map((l) => l.textContent?.trim());
    expect(faltas).toEqual([
      'Hay 2 actividades sin terminar (pendiente, en curso o en pausa).',
      'Hay 1 línea de mano de obra autorizada sin realizar.',
      'Hay 2 refacciones autorizadas pendientes de entregar.',
      'Hay trabajo adicional por autorizar: la orden no pasa a calidad esperándolo.',
    ]);
    expect(m.el.querySelector('[data-error-terminar] [role="alert"]')).not.toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('403 core.permiso.denegado: dice que solo el responsable o el jefe', async () => {
    const m = await montar();
    terminar(m.el)!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush(fallar('core.permiso.denegado'), { status: 403, statusText: 'Forbidden' });
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1`).flush(EN_PROCESO);
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-terminar]')!.textContent).toContain(
      'Termina el trabajo el técnico responsable de la orden o el jefe de taller.',
    );
  });

  it('409 tal.orden.estado_no_admitido: mensaje en español y relee la orden', async () => {
    const m = await montar();
    terminar(m.el)!.click();
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush(fallar('tal.orden.estado_no_admitido'), { status: 409, statusText: 'Conflict' });
    await asentar(m.f);
    m.ctl.expectOne(`${TAL}/ordenes/o-1`).flush({ ...EN_PROCESO, estado: 'enEsperaRefaccion' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-terminar]')!.textContent).toContain(
      'La orden no admite esta operación en su estado actual.',
    );
    expect(terminar(m.el)).toBeNull();
  });

  it('respuesta perdida: el reintento del mismo cuerpo repite la misma Idempotency-Key (IntentoLogico)', async () => {
    const m = await montar();
    terminar(m.el)!.click();
    await asentar(m.f);
    const primera = m.ctl.expectOne(URL);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await asentar(m.f);
    // Sigue en proceso con la misma versión: no se sabe si se aplicó.
    m.ctl.expectOne(`${TAL}/ordenes/o-1`).flush(EN_PROCESO);
    await asentar(m.f);
    terminar(m.el)!.click();
    await asentar(m.f);
    const segunda = m.ctl.expectOne(URL);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(segunda.request.body).toEqual({ version: 7 });
  });

  it('doble toque deja una sola petición; el botón es un botón nativo alcanzable con Tab', async () => {
    const m = await montar();
    const b = terminar(m.el)!;
    expect(b.tagName).toBe('BUTTON');
    expect(b.tabIndex).toBe(0);
    b.click();
    b.click();
    await asentar(m.f);
    expect(m.ctl.match(URL).length).toBe(1);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
