import { TestBed } from '@angular/core/testing';
import { RES_APLICA } from '../../pruebas/aut';
import { ResultadosDePartes } from './resultados-de-partes';

describe('ResultadosDePartes (IT-561)', () => {
  it('SPEC-AUT-001 §5.1: las acciones del renglón van juntas en el contenedor que envuelve', async () => {
    const f = TestBed.createComponent(ResultadosDePartes);
    f.componentRef.setInput('filas', [RES_APLICA]);
    f.componentRef.setInput('conPase', true);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    const grupo = (f.nativeElement as HTMLElement).querySelector('.acciones-parte');
    expect(grupo?.querySelector('[data-agregar-a-cotizacion]')).not.toBeNull();
    expect(grupo?.textContent).toContain('Ficha');
  });
});
