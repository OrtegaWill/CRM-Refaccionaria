import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { interceptorDelPortal } from '../portal.interceptor';
import type { ResultadoDePublicar } from '../publicacion.tipos';
import { SesionDelPortal } from '../sesion-del-portal';
import type { FaltanteDelBorrador } from '../versiones.tipos';
import { PublicarVersion, RestaurarVersion } from './publicar-version';

/** Literales propios (L4). Datos ficticios. */
const P = '/api/v1/portal';
const PUBLICAR = `${P}/versiones`;
const version = (numero: number, mas: object = {}) => ({
  numero,
  nota: 'Nota ficticia',
  tamano: 1024,
  restauradaDe: null,
  publicadaEn: '2026-12-15T17:00:00Z',
  publicadaPor: 'u-1',
  ...mas,
});

@Component({
  imports: [PublicarVersion, RestaurarVersion],
  template: `
    <app-portal-publicar-version
      [empresaId]="empresaId()"
      [ambito]="'empresa'"
      [huella]="huella()"
      [base]="base()"
      [faltantes]="faltantes()"
      [proporcion]="0.25"
      [precios]="12"
      (publicada)="publicadas.push($event)"
      (recargar)="recargas = recargas + 1"
    />
    <app-portal-restaurar-version
      [numero]="6"
      [ambito]="'empresa'"
      [empresaId]="empresaId()"
      (restaurada)="restauradas.push($event)"
    />
  `,
})
class Anfitrion {
  readonly empresaId = signal('e-1');
  readonly huella = signal<string | null>('huella-1');
  readonly base = signal<{ numero: number; publicadaEn: string } | null>({
    numero: 7,
    publicadaEn: '2026-12-14T16:00:00Z',
  });
  readonly faltantes = signal<readonly FaltanteDelBorrador[]>([]);
  publicadas: ResultadoDePublicar[] = [];
  restauradas: ResultadoDePublicar[] = [];
  recargas = 0;
}

async function montar() {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([interceptorDelPortal])),
      provideHttpClientTesting(),
    ],
  });
  const sesion = TestBed.inject(SesionDelPortal);
  sesion.entro('marca-uno');
  sesion.completo('marca-dos');
  const f = TestBed.createComponent(Anfitrion);
  const ctl = TestBed.inject(HttpTestingController);
  const raiz = (): HTMLElement => f.nativeElement;
  const listo = async () => {
    for (let i = 0; i < 4; i++) {
      await new Promise((r) => setTimeout(r));
      f.detectChanges();
    }
    await f.whenStable();
  };
  await listo();
  const q = <T extends HTMLElement>(sel: string) => raiz().querySelector<T>(sel);
  const escribir = async (sel: string, texto: string) => {
    const t = q<HTMLTextAreaElement>(sel)!;
    t.value = texto;
    t.dispatchEvent(new Event('input'));
    await listo();
  };
  const pulsar = async (sel: string) => {
    q(sel)!.click();
    await listo();
  };
  const posts = () => ctl.match((r) => r.url === PUBLICAR && r.method === 'POST');
  const foco = () => raiz().ownerDocument.activeElement;
  return { f, ctl, raiz, listo, q, escribir, pulsar, posts, foco, sesion, h: f.componentInstance };
}

/** Escribe la nota y llega a la confirmación. */
async function aConfirmar(m: Awaited<ReturnType<typeof montar>>, nota = 'Lista de diciembre') {
  await m.escribir('[data-nota]', nota);
  await m.pulsar('[data-publicar]');
}

describe('Portal: publicar el borrador (IT-707; SPEC-SYN-003 §6 «Publicar»)', () => {
  it('mutación 2: con faltantes o sin huella, Publicar está deshabilitado y no hay POST', async () => {
    const m = await montar();
    m.h.faltantes.set([{ campo: 'cat.precio', mensaje: 'Falta la lista base.' }]);
    await m.listo();
    expect(m.q<HTMLButtonElement>('[data-publicar]')!.disabled).toBe(true);
    expect(m.q('[data-bloqueo]')!.textContent).toContain('mientras falten datos');
    await m.escribir('[data-nota]', 'Nota');
    m.q<HTMLButtonElement>('[data-publicar]')!.disabled = false; // aunque se fuerce el botón
    await m.pulsar('[data-publicar]');
    expect(m.q('[data-confirmacion]')).toBeNull();
    m.q<HTMLButtonElement>('[data-publicar]')!.disabled = true;

    m.h.faltantes.set([]);
    m.h.huella.set(null);
    await m.listo();
    expect(m.q<HTMLButtonElement>('[data-publicar]')!.disabled).toBe(true);
    expect(m.q('[data-bloqueo]')!.textContent).toContain('ver primero qué cambia');
    m.h.huella.set('huella-1');
    m.h.empresaId.set('');
    await m.listo();
    expect(m.q<HTMLButtonElement>('[data-publicar]')!.disabled).toBe(true);
    expect(m.posts()).toHaveLength(0);
  });

  it('mutación 6: nota vacía o de más de 500 no avanza; la nota va recortada', async () => {
    const m = await montar();
    await aConfirmar(m, '   ');
    expect(m.q('[data-error-nota]')!.textContent).toContain('obligatoria');
    expect(m.q('[data-confirmacion]')).toBeNull();
    await aConfirmar(m, 'x'.repeat(501));
    expect(m.q('[data-error-nota]')!.textContent).toContain('500');
    expect(m.q('[data-confirmacion]')).toBeNull();
    await aConfirmar(m, '  ' + 'y'.repeat(500) + '  ');
    expect(m.q('[data-confirmacion]')).not.toBeNull();
    await m.pulsar('[data-confirmar]');
    const [req] = m.posts();
    expect(req.request.body).toEqual({
      ambito: 'empresa',
      nota: 'y'.repeat(500),
      huellaDelBorrador: 'huella-1',
    });
    expect(req.request.params.get('empresaId')).toBe('e-1');
    expect(req.request.headers.has('Idempotency-Key')).toBe(false);
  });

  it('la confirmación resume contra qué versión y cuántos precios cambian; Escape cancela y regresa el foco', async () => {
    const m = await montar();
    await aConfirmar(m);
    expect(m.q('[data-resumen-publicar]')!.textContent).toContain(
      'Contra la versión 7, 12 precios cambian (25',
    );
    expect(m.foco()).toBe(m.q('[data-titulo-confirmacion]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    m.q('[data-confirmacion]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await m.listo();
    expect(m.q('[data-confirmacion]')).toBeNull();
    expect(m.foco()).toBe(m.q('[data-publicar]'));
    expect(m.posts()).toHaveLength(0);
  });

  it('mutación 3: doble clic en confirmar manda un solo POST', async () => {
    const m = await montar();
    await aConfirmar(m);
    const b = m.q<HTMLButtonElement>('[data-confirmar]')!;
    b.click();
    b.click();
    await m.listo();
    expect(m.posts()).toHaveLength(1);
  });

  it('mutación 4: 201 dice «publicada»; 200 dice «ya estaba publicada», no una nueva', async () => {
    const m = await montar();
    await aConfirmar(m);
    await m.pulsar('[data-confirmar]');
    m.posts()[0].flush(version(8), { status: 201, statusText: 'Created' });
    await m.listo();
    expect(m.q('[data-resultado]')!.textContent).toContain('Versión 8 publicada');
    expect(m.foco()).toBe(m.q('[data-resultado]'));
    expect(m.h.publicadas.map((p) => p.creada)).toEqual([true]);

    await aConfirmar(m);
    await m.pulsar('[data-confirmar]');
    m.posts()[0].flush(version(8), { status: 200, statusText: 'OK' });
    await m.listo();
    const texto = m.q('[data-resultado]')!.textContent!;
    expect(texto).toContain('Ya estaba publicada como versión 8');
    expect(texto).not.toContain('Versión 8 publicada');
    expect(m.h.publicadas.map((p) => p.creada)).toEqual([true, false]);
  });

  it('mutación 1: el 409 avisa, emite recargar y nunca reintenta, ni con la huella nueva', async () => {
    const m = await montar();
    await aConfirmar(m);
    await m.pulsar('[data-confirmar]');
    m.posts()[0].flush(
      { codigo: 'syn.version.borrador_cambio', mensaje: 'x' },
      { status: 409, statusText: 'Conflict' },
    );
    m.h.huella.set('huella-2');
    await m.listo();
    expect(m.q('[data-resultado]')!.textContent).toContain(
      'El borrador cambió mientras usted lo revisaba; vuelva a ver las diferencias',
    );
    expect(m.h.recargas).toBe(1);
    expect(m.posts()).toHaveLength(0);
    expect(m.q('[data-confirmacion]')).toBeNull();
    m.ctl.verify();
  });

  it('el borrador cambió durante la confirmación: no se manda la huella vieja ni la nueva', async () => {
    const m = await montar();
    await aConfirmar(m);
    m.h.huella.set('huella-2');
    await m.listo();
    await m.pulsar('[data-confirmar]');
    expect(m.posts()).toHaveLength(0);
    expect(m.q('[data-confirmacion]')).toBeNull();
  });

  it('mutación 5: segundo factor cancelado no publica ni reintenta', async () => {
    const m = await montar();
    await aConfirmar(m);
    await m.pulsar('[data-confirmar]');
    m.posts()[0].flush(
      { codigo: 'portal.sesion.confirmar', mensaje: 'x' },
      { status: 403, statusText: 'Forbidden' },
    );
    await m.listo();
    expect(m.sesion.confirmando()).toBe(true);
    m.sesion.cancelarConfirmacion();
    await m.listo();
    expect(m.q('[data-resultado]')!.textContent).toContain(
      'No se publicó: no se repitió el segundo factor',
    );
    expect(m.posts()).toHaveLength(0);
    expect(m.h.publicadas).toEqual([]);
    m.ctl.verify();
  });

  it('422 no_publicable muestra el detalle por campo', async () => {
    const m = await montar();
    await aConfirmar(m);
    await m.pulsar('[data-confirmar]');
    m.posts()[0].flush(
      {
        codigo: 'syn.version.no_publicable',
        mensaje: 'x',
        detalle: [{ campo: 'cat.precio', mensaje: 'Falta la lista base.' }],
      },
      { status: 422, statusText: 'x' },
    );
    await m.listo();
    expect(m.q('[data-resultado]')!.textContent).toContain('Faltan datos para publicar');
    expect(m.q('[data-detalle]')!.textContent).toContain('cat.precio: Falta la lista base.');
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('sin respuesta: el envío queda congelado y se repite idéntico', async () => {
    const m = await montar();
    await aConfirmar(m);
    await m.pulsar('[data-confirmar]');
    m.posts()[0].error(new ProgressEvent('error'), { status: 0 });
    m.h.huella.set('huella-2');
    await m.listo();
    expect(m.q('[data-cancelar]')).toBeNull();
    expect(m.q('[data-confirmar]')!.textContent).toContain('Repetir el mismo envío');
    await m.pulsar('[data-confirmar]');
    const [otra] = m.posts();
    expect(otra.request.body).toEqual({
      ambito: 'empresa',
      nota: 'Lista de diciembre',
      huellaDelBorrador: 'huella-1',
    });
    otra.flush(version(8), { status: 200, statusText: 'OK' });
    await m.listo();
    expect(m.q('[data-resultado]')!.textContent).toContain('Ya estaba publicada como versión 8');
  });
});

describe('Portal: restaurar una versión (IT-707; SPEC-SYN-003 §6)', () => {
  const RESTAURAR = `${P}/versiones/6/restaurar`;

  it('explica que no cambia el borrador, pide nota y manda solo la nota recortada', async () => {
    const m = await montar();
    await m.pulsar('[data-restaurar]');
    expect(m.q('[data-explicacion]')!.textContent).toContain('No cambia el borrador');
    expect(m.foco()).toBe(m.q('[data-titulo-restaurar]'));
    expect(await violacionesAxe(m.raiz())).toEqual([]);
    await m.pulsar('[data-confirmar-restaurar]');
    expect(m.q('[data-error-nota]')!.textContent).toContain('obligatoria');
    expect(m.ctl.match((r) => r.url === RESTAURAR)).toHaveLength(0);
    await m.escribir('[data-nota-restaurar]', '  Volver a la 6  ');
    const b = m.q<HTMLButtonElement>('[data-confirmar-restaurar]')!;
    b.click();
    b.click();
    await m.listo();
    const reqs = m.ctl.match((r) => r.url === RESTAURAR);
    expect(reqs).toHaveLength(1);
    expect(reqs[0].request.body).toEqual({ nota: 'Volver a la 6' });
    expect(reqs[0].request.params.get('empresaId')).toBe('e-1');
    expect(reqs[0].request.params.get('ambito')).toBe('empresa');
    reqs[0].flush(version(9, { restauradaDe: 6 }), { status: 201, statusText: 'Created' });
    await m.listo();
    expect(m.q('[data-resultado-restaurar]')!.textContent).toContain(
      'Versión 6 restaurada como versión 9',
    );
    expect(m.h.restauradas).toHaveLength(1);
  });

  it('segundo factor cancelado no restaura ni reintenta; Escape cierra y regresa el foco', async () => {
    const m = await montar();
    await m.pulsar('[data-restaurar]');
    m.q('[data-confirmacion-restaurar]')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape' }),
    );
    await m.listo();
    expect(m.foco()).toBe(m.q('[data-restaurar]'));
    await m.pulsar('[data-restaurar]');
    await m.escribir('[data-nota-restaurar]', 'Nota');
    await m.pulsar('[data-confirmar-restaurar]');
    m.ctl
      .expectOne((r) => r.url === RESTAURAR)
      .flush({ codigo: 'portal.sesion.confirmar', mensaje: 'x' }, { status: 403, statusText: 'x' });
    await m.listo();
    m.sesion.cancelarConfirmacion();
    await m.listo();
    expect(m.q('[data-resultado-restaurar]')!.textContent).toContain(
      'No se restauró: no se repitió el segundo factor',
    );
    expect(m.ctl.match((r) => r.url === RESTAURAR)).toHaveLength(0);
    expect(m.h.restauradas).toEqual([]);
  });

  it('422 sin campo de nota: el panel sigue abierto con la nota y el aviso va dentro del panel', async () => {
    const m = await montar();
    await m.pulsar('[data-restaurar]');
    await m.escribir('[data-nota-restaurar]', 'Volver a la 6');
    await m.pulsar('[data-confirmar-restaurar]');
    m.ctl
      .expectOne((r) => r.url === RESTAURAR)
      .flush(
        { codigo: 'syn.version.no_restaurable', mensaje: 'La versión 6 ya no se puede restaurar.' },
        { status: 422, statusText: 'x' },
      );
    await m.listo();
    expect(m.q('[data-confirmacion-restaurar]')).not.toBeNull();
    expect(m.q<HTMLTextAreaElement>('[data-nota-restaurar]')!.value).toBe('Volver a la 6');
    expect(m.q('[data-aviso-panel-restaurar]')!.textContent).toContain(
      'La versión 6 ya no se puede restaurar.',
    );
    expect(m.foco()).toBe(m.q('[data-aviso-panel-restaurar]'));
    expect(m.h.restauradas).toEqual([]);
    expect(await violacionesAxe(m.raiz())).toEqual([]);
  });

  it('IT-738 AC1: 422 con campos.nota marca el campo, enfoca la nota y no muestra aviso aparte', async () => {
    const m = await montar();
    await m.pulsar('[data-restaurar]');
    await m.escribir('[data-nota-restaurar]', 'Nota');
    await m.pulsar('[data-confirmar-restaurar]');
    m.ctl
      .expectOne((r) => r.url === RESTAURAR)
      .flush(
        { codigo: 'syn.datos_invalidos', mensaje: 'x', campos: { nota: 'La nota es muy corta.' } },
        { status: 422, statusText: 'x' },
      );
    await m.listo();
    expect(m.q('[data-confirmacion-restaurar]')).not.toBeNull();
    expect(m.q('[data-error-nota]')!.textContent).toContain('La nota es muy corta.');
    expect(m.q<HTMLTextAreaElement>('[data-nota-restaurar]')!.value).toBe('Nota');
    expect(m.q('[data-aviso-panel-restaurar]')).toBeNull();
    expect(m.foco()).toBe(m.q('[data-nota-restaurar]'));
    expect(m.h.restauradas).toEqual([]);
  });

  it('sin empresa resuelta no se ofrece restaurar', async () => {
    const m = await montar();
    m.h.empresaId.set('');
    await m.listo();
    expect(m.q<HTMLButtonElement>('[data-restaurar]')!.disabled).toBe(true);
  });
});
