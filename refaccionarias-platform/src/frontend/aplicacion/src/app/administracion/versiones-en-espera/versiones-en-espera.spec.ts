import { TestBed } from '@angular/core/testing';
import { formatearFechaHora } from '@nucleo';
import { NotificacionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../../pruebas/aplicacion';
import { VersionesEnEsperaPantalla } from './versiones-en-espera';

// Literales propios del contrato de IT-704 (L4). Datos ficticios.
const LISTA = `${API}/syn/versiones/en-espera`;
const CONFIRMAR = `${API}/syn/versiones/empresa/7/confirmar`;
const RECHAZAR = `${API}/syn/versiones/empresa/7/rechazar`;
const PERMISO = { permiso: 'syn.version.confirmar', limite: null };
const PARAMETROS = { permiso: 'core.parametro.editar', limite: null };
const VERSION = {
  ambito: 'empresa',
  numero: 7,
  proporcionPct: 12.5,
  preciosQueCambian: 25,
  preciosComparados: 200,
  enEsperaDesde: '2026-12-15T16:30:00Z',
};
const OTRA = {
  ambito: 'automotriz',
  numero: 3,
  proporcionPct: 40,
  preciosQueCambian: 8,
  preciosComparados: 20,
  enEsperaDesde: '2026-12-14T10:00:00Z',
};
const CON_UMBRAL = { umbralPct: 10, elementos: [VERSION, OTRA] };

async function montar(
  respuesta: object = CON_UMBRAL,
  permisos = [PERMISO],
  banderas: object = { core002: true },
) {
  const ctl = configurar([], { banderas: banderas as never });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(VersionesEnEsperaPantalla);
  f.detectChanges();
  if (permisos.some((p) => p.permiso === PERMISO.permiso)) {
    ctl.expectOne(LISTA).flush(respuesta);
  }
  await asentar(f);
  const notificar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
  return { f, ctl, el: f.nativeElement as HTMLElement, notificar };
}
const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;
const fila = (el: HTMLElement, v = 'empresa-7') =>
  el.querySelector(`[data-version="${v}"]`) as HTMLElement;

describe('Versiones en espera (IT-709; SPEC-SYN-002 §8.5, DEC-284 y DEC-286)', () => {
  afterEach(limpiar);

  it('lista ámbito, número, proporción tal cual en porcentaje, «x de y» y desde cuándo', async () => {
    const { el } = await montar();
    const t = fila(el).textContent ?? '';
    expect(t).toContain('Versión 7 de Empresa');
    // proporcionPct ya viene en porcentaje: 12.5 es «12.5 %», no «1,250 %».
    expect(fila(el).querySelector('[data-proporcion]')?.textContent).toContain('12.5 %');
    expect(t).toContain('25 de 200 precios cambian');
    expect(t).toContain(`En espera desde ${formatearFechaHora('2026-12-15T16:30:00Z')}`);
    expect(fila(el, 'automotriz-3').textContent).toContain('Versión 3 de Automotriz');
    expect(el.querySelector('[data-umbral]')?.textContent).toContain('10 %');
    expect(el.querySelector('[data-sin-umbral]')).toBeNull();
  });

  it('umbral null: aviso de que se aplican sin confirmación, con enlace a Parámetros si hay permiso', async () => {
    const { el } = await montar({ umbralPct: null, elementos: [] }, [PERMISO, PARAMETROS]);
    const aviso = el.querySelector('[data-sin-umbral]');
    expect(aviso?.textContent).toContain(
      'Umbral sin capturar: las versiones se aplican sin pedir confirmación',
    );
    expect(aviso?.querySelector('a[data-ir-parametros]')?.getAttribute('href')).toBe(
      '/administracion/parametros',
    );
    expect(el.textContent).toContain('No hay versiones en espera');
  });

  it('umbral null sin permiso de Parámetros: el aviso sigue, sin enlace', async () => {
    const { el } = await montar({ umbralPct: null, elementos: [VERSION] });
    expect(el.querySelector('[data-sin-umbral]')).not.toBeNull();
    expect(el.querySelector('[data-ir-parametros]')).toBeNull();
  });

  it('confirmar abre un diálogo con resumen y consecuencia; solo al aceptar hace el POST {} con clave', async () => {
    const { f, ctl, el, notificar } = await montar();
    boton(el, 'Confirmar Versión 7 de Empresa')?.click();
    await asentar(f);
    ctl.expectNone(CONFIRMAR);
    const d = dialogo();
    expect(d?.textContent).toContain('12.5 %');
    expect(d?.textContent).toContain('25 de 200 precios cambian');
    expect(d?.textContent).toContain('los precios cambian ya en esta sucursal');
    boton(d as HTMLElement, 'Confirmar')?.click();
    await asentar(f);
    const q = ctl.expectOne(CONFIRMAR);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({});
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ambito: 'empresa', numero: 7, estado: 'activa' });
    await asentar(f);
    expect(notificar).toHaveBeenCalledWith(expect.stringContaining('confirmada'));
    ctl.expectOne(LISTA).flush({ umbralPct: 10, elementos: [OTRA] });
    await asentar(f);
    expect(fila(el)).toBeNull();
    expect(document.activeElement?.hasAttribute('data-titulo')).toBe(true);
  });

  it('cancelar el diálogo no llama al servidor', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Confirmar Versión 7 de Empresa')?.click();
    await asentar(f);
    boton(dialogo() as HTMLElement, 'Cancelar')?.click();
    await asentar(f);
    ctl.expectNone(CONFIRMAR);
  });

  it('rechazar sin motivo no envía y lo dice en su campo; con motivo manda { motivo } exacto', async () => {
    const { f, ctl, el, notificar } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    const area = el.querySelector('[data-motivo]') as HTMLTextAreaElement;
    expect(document.activeElement).toBe(area);
    expect(el.textContent).toContain('sigue vendiendo con la versión anterior');
    expect(area.maxLength).toBe(500);
    escribir(area, '   ');
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    ctl.expectNone(RECHAZAR);
    expect(el.querySelector('[data-falta-motivo]')?.textContent).toContain('Escribe el motivo');
    expect(area.getAttribute('aria-invalid')).toBe('true');

    escribir(area, ' Precios de prueba ');
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    const q = ctl.expectOne(RECHAZAR);
    expect(q.request.body).toEqual({ motivo: 'Precios de prueba' });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ambito: 'empresa', numero: 7, estado: 'rechazada', motivo: 'Precios de prueba' });
    await asentar(f);
    expect(notificar).toHaveBeenCalledWith(expect.stringContaining('rechazada'));
    ctl.expectOne(LISTA).flush(CON_UMBRAL);
    await asentar(f);
    expect(el.querySelector('[data-motivo]')).toBeNull();
    expect(document.activeElement).toBe(fila(el));
  });

  it('409: no es éxito; avisa «Ya no está en espera» y recarga la lista', async () => {
    const { f, ctl, el, notificar } = await montar();
    boton(el, 'Confirmar Versión 7 de Empresa')?.click();
    await asentar(f);
    boton(dialogo() as HTMLElement, 'Confirmar')?.click();
    await asentar(f);
    ctl
      .expectOne(CONFIRMAR)
      .flush({ codigo: 'syn.version.transicion_invalida' }, { status: 409, statusText: 'x' });
    await asentar(f);
    ctl.expectOne(LISTA).flush({ umbralPct: 10, elementos: [OTRA] });
    await asentar(f);
    expect(notificar).not.toHaveBeenCalled();
    expect(el.querySelector('[data-conflicto]')?.textContent).toContain(
      'Ya no está en espera: llegó una más nueva o alguien la resolvió',
    );
    expect(fila(el)).toBeNull();
    ctl.expectNone(CONFIRMAR);
  });

  it('IT-738 AC4: 409 al rechazar no es éxito; avisa «Ya no está en espera» y vuelve a pedir la lista', async () => {
    const { f, ctl, el, notificar } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    escribir(el.querySelector('[data-motivo]') as HTMLTextAreaElement, 'Precios de prueba');
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne(RECHAZAR)
      .flush({ codigo: 'syn.version.transicion_invalida' }, { status: 409, statusText: 'x' });
    await asentar(f);
    ctl.expectOne(LISTA).flush({ umbralPct: 10, elementos: [OTRA] });
    await asentar(f);
    expect(notificar).not.toHaveBeenCalledWith(expect.stringContaining('rechazada'));
    expect(el.querySelector('[data-conflicto]')?.textContent).toContain(
      'Ya no está en espera: llegó una más nueva o alguien la resolvió',
    );
    expect(fila(el)).toBeNull();
    ctl.expectNone(RECHAZAR);
  });

  it('IT-814 409 al RECHAZAR: no notifica éxito, muestra [data-conflicto], relee la lista una sola vez y no reenvía', async () => {
    const { f, ctl, el, notificar } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    escribir(el.querySelector('[data-motivo]') as HTMLTextAreaElement, 'Precios de prueba');
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne(RECHAZAR)
      .flush({ codigo: 'syn.version.transicion_invalida' }, { status: 409, statusText: 'x' });
    await asentar(f);
    // Una sola relectura tras el 409: la lista se vuelve a pedir una vez y no hay más peticiones.
    ctl.expectOne(LISTA).flush({ umbralPct: 10, elementos: [OTRA] });
    await asentar(f);
    ctl.expectNone(LISTA);
    ctl.expectNone(RECHAZAR);
    expect(notificar).not.toHaveBeenCalledWith(expect.stringContaining('rechazada'));
    expect(notificar).not.toHaveBeenCalled();
    expect(el.querySelector('[data-conflicto]')?.textContent).toContain(
      'Ya no está en espera: llegó una más nueva o alguien la resolvió',
    );
    expect(fila(el)).toBeNull();
  });

  it('403 del servidor se muestra en su lugar y no recarga', async () => {
    const { f, ctl, el, notificar } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    escribir(el.querySelector('[data-motivo]'), 'No aplica');
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    ctl
      .expectOne(RECHAZAR)
      .flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(notificar).not.toHaveBeenCalledWith(expect.stringContaining('rechazada'));
    ctl.expectNone(LISTA);
    expect(document.activeElement).toBe(fila(el));
  });

  it('sin el permiso: estado vacío, sin consultar ni ofrecer acciones', async () => {
    const { el, ctl } = await montar(CON_UMBRAL, [PARAMETROS]);
    ctl.expectNone(LISTA);
    expect(el.textContent).toContain('No tienes permiso para confirmar versiones');
    expect(el.querySelector('[data-confirmar]')).toBeNull();
  });

  it('doble clic en «Rechazar versión» manda un solo POST; mientras está en vuelo no se abre otro', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    escribir(el.querySelector('[data-motivo]'), 'Motivo uno');
    const enviar = el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement;
    enviar.click();
    enviar.click();
    el.querySelector('form')?.dispatchEvent(new Event('submit', { cancelable: true }));
    await asentar(f);
    const q = ctl.match(RECHAZAR);
    expect(q.length).toBe(1);
    boton(el, 'Confirmar Versión 3 de Automotriz')?.click();
    await asentar(f);
    expect(dialogo()).toBeNull();
    q[0].flush({ ambito: 'empresa', numero: 7, estado: 'rechazada', motivo: 'Motivo uno' });
    await asentar(f);
    ctl.expectOne(LISTA).flush(CON_UMBRAL);
  });

  it('doble clic en «Confirmar» del diálogo manda un solo POST', async () => {
    const { f, ctl, el } = await montar();
    const abrir = boton(el, 'Confirmar Versión 7 de Empresa') as HTMLButtonElement;
    abrir.click();
    abrir.click();
    await asentar(f);
    expect(document.querySelectorAll('[role="alertdialog"]').length).toBe(1);
    const aceptar = boton(dialogo() as HTMLElement, 'Confirmar') as HTMLButtonElement;
    aceptar.click();
    aceptar.click();
    await asentar(f);
    expect(ctl.match(CONFIRMAR).length).toBe(1);
  });

  it('una respuesta perdida no se reintenta sola; el reintento manual usa la misma clave', async () => {
    const { f, ctl, el } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    escribir(el.querySelector('[data-motivo]'), 'Motivo dos');
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    const q1 = ctl.expectOne(RECHAZAR);
    const clave = q1.request.headers.get('Idempotency-Key');
    q1.error(new ProgressEvent('error'), { status: 0 });
    await asentar(f);
    ctl.expectNone(RECHAZAR);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    const q2 = ctl.expectOne(RECHAZAR);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    q2.flush({ ambito: 'empresa', numero: 7, estado: 'rechazada', motivo: 'Motivo dos' });
    await asentar(f);
    ctl.expectOne(LISTA).flush(CON_UMBRAL);
  });

  it('teclado: Escape en el motivo cierra el formulario y el foco vuelve a «Rechazar»', async () => {
    const { f, el } = await montar();
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    const area = el.querySelector('[data-motivo]') as HTMLTextAreaElement;
    area.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await asentar(f);
    expect(el.querySelector('[data-motivo]')).toBeNull();
    expect(document.activeElement).toBe(fila(el).querySelector('[data-rechazar]'));
  });

  it('axe sin violaciones, con la lista, el aviso sin umbral y el formulario de rechazo abiertos', async () => {
    const { f, el } = await montar({ umbralPct: null, elementos: [VERSION] }, [
      PERMISO,
      PARAMETROS,
    ]);
    expect(await violacionesAxe(el)).toEqual([]);
    boton(el, 'Rechazar Versión 7 de Empresa')?.click();
    await asentar(f);
    (el.querySelector('[data-enviar-rechazo]') as HTMLButtonElement).click();
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
