import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ArchivoGuardado, TAMANO_MAXIMO_DE_ARCHIVO } from '@nucleo/control';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { CargaArchivo } from './carga-archivo';

@Component({
  imports: [CargaArchivo],
  template: `<app-carga-archivo
    entidad="orden-servicio"
    entidadId="o-1"
    (subido)="recibidos.push($event)"
  />`,
})
class Anfitrion {
  recibidos: ArchivoGuardado[] = [];
}

const URL = `${API}/core/archivos`;

function archivo(nombre: string, tipo: string, bytes = 10) {
  const f = new File([new Uint8Array(Math.min(bytes, 100))], nombre, { type: tipo });
  if (bytes > 100) Object.defineProperty(f, 'size', { value: bytes });
  return f;
}
function elegir(el: HTMLElement, f: File) {
  const input = el.querySelector('input[type="file"]') as HTMLInputElement;
  Object.defineProperty(input, 'files', { configurable: true, value: [f] });
  input.dispatchEvent(new Event('change', { bubbles: true }));
}

async function montar() {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(ctl);
  const f = TestBed.createComponent(Anfitrion);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
const enviar = (el: HTMLElement) => el.querySelector('button[type="submit"]') as HTMLButtonElement;

describe('Carga de archivos (IT-020, alcance 10; SPEC-CORE-002 §5.1)', () => {
  afterEach(limpiar);

  it('un tipo no permitido se rechaza en el cliente, sin subir', async () => {
    const { f, ctl, el } = await montar();
    elegir(el, archivo('virus.exe', 'application/x-msdownload'));
    await asentar(f);
    expect(el.querySelector('[data-rechazo]')?.textContent).toContain('JPG o PNG y documentos PDF');
    expect(enviar(el).disabled).toBe(true);
    ctl.expectNone(URL);
  });

  it('más de 10 MB se rechaza en el cliente', async () => {
    const { f, el } = await montar();
    elegir(el, archivo('grande.pdf', 'application/pdf', TAMANO_MAXIMO_DE_ARCHIVO + 1));
    await asentar(f);
    expect(el.querySelector('[data-rechazo]')?.textContent).toContain('10 MB');
    expect(enviar(el).disabled).toBe(true);
  });

  it('sube en multiparte con archivo, entidad y entidadId, y emite lo que responde el servidor', async () => {
    const { f, ctl, el } = await montar();
    elegir(el, archivo('foto.png', 'image/png'));
    await asentar(f);
    enviar(el).click();
    await asentar(f);
    const q = ctl.expectOne(URL);
    const cuerpo = q.request.body as FormData;
    expect(q.request.method).toBe('POST');
    expect((cuerpo.get('archivo') as File).name).toBe('foto.png');
    expect(cuerpo.get('entidad')).toBe('orden-servicio');
    expect(cuerpo.get('entidadId')).toBe('o-1');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    const guardado = {
      id: 'a-1',
      nombre: 'foto.png',
      tipo: 'image/png',
      tamano: 10,
      creadoEn: '2026-12-01T10:00:00Z',
    };
    q.flush(guardado, { status: 201, statusText: 'Created' });
    await asentar(f);
    expect(f.componentInstance.recibidos).toEqual([guardado]);
    expect(enviar(el).disabled).toBe(true);
  });

  it('los 422 del servidor (tipo, tamaño, disco lleno) se muestran', async () => {
    const { f, ctl, el } = await montar();
    for (const [codigo, texto] of [
      ['core.archivo.tipo_no_permitido', 'tipo de archivo no está permitido'],
      ['core.archivo.demasiado_grande', 'demasiado grande'],
      ['core.archivo.disco_lleno', 'casi lleno'],
    ]) {
      elegir(el, archivo('a.pdf', 'application/pdf'));
      await asentar(f);
      enviar(el).click();
      await asentar(f);
      ctl.expectOne(URL).flush({ codigo }, { status: 422, statusText: 'x' });
      await asentar(f);
      expect(el.querySelector('[data-error]')?.textContent).toContain(texto);
    }
  });

  it('criterio 7: axe sin violaciones', async () => {
    const { el } = await montar();
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
