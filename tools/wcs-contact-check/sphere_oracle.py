"""Independent R4B-style convex QP reference for C# sphere sweep fixtures.
No feature-intersection equations from CameraSphere are used.
Requires numpy and scipy; offline generator, not a game or CI dependency.
"""
import numpy as np
from scipy.optimize import minimize

state = 4402

def next_u32():
    global state
    state ^= (state << 13) & 0xffffffff
    state ^= state >> 17
    state ^= (state << 5) & 0xffffffff
    return state

def point(scale):
    return (np.array([145., 45., 4.]) +
            np.array([int(next_u32() % 2049) - 1024 for _ in range(3)])
            * scale / 1024).astype(np.float32).astype(float)

def cases():
    global state
    state = 4402
    for i in range(160):
        scale = (1/32, 1/4, 1, 4, 32)[i % 5]
        a,b,c,start,end = [point(scale) for _ in range(5)]
        r = (32 + next_u32() % 481) * scale / 1024
        # Normalize after rounding world inputs to the engine's float format.
        A = np.column_stack((end-start, a-b, a-c))/scale
        offset = (start-a)/scale
        r2 = ((r+1e-8)/scale)**2
        def fun(x):
            v=A@x+offset
            return v@v
        def jac(x):
            return 2*A.T@(A@x+offset)
        def qp(t):
            opt=minimize(fun,[t*.5,.25,.25],jac=jac,
                bounds=[(0,t),(0,1),(0,1)],
                constraints=[{'type':'ineq','fun':lambda x:1-x[1]-x[2],
                              'jac':lambda x:np.array([0.,-1.,-1.])}],
                method='SLSQP',options={'ftol':1e-13,'maxiter':200})
            if not opt.success or opt.x[1]+opt.x[2]>1+1e-9:
                raise RuntimeError((i,t,opt.message,opt.x))
            return opt.fun-r2
        first,last=qp(0),qp(1)
        assert abs(first)>1e-8 and abs(last)>1e-8,(i,first,last)
        if first<0: yield -1.; continue
        if last>0: yield -2.; continue
        # A prefix contains contact iff its convex minimum distance <= radius.
        lo,hi=0.,1.
        for _ in range(32):
            mid=(lo+hi)/2
            if qp(mid)<=0: hi=mid
            else: lo=mid
        yield (lo+hi)/2

if __name__=='__main__':
    expected=list(cases())
    print('Initial:',expected.count(-1.),'Clear:',expected.count(-2.),
          'Impact:',sum(x>=0 for x in expected))
    for i in range(0,len(expected),10):
        print(', '.join(f'{x:.8f}' if x>=0 else str(int(x)) for x in expected[i:i+10])+',')
