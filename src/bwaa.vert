#version 330 core
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec3 color;
layout(location=3) in vec2 uv;
uniform mat4 uModel, uState, uTorso, uMood, uLimb, uFace, uArms[2];
uniform int uMaterial;
uniform float uArg;
uniform float uKeys[65];
out vec3 P,N,C,Q;
out vec2 U;
out vec2 joinShade;
const float PI=3.14159265;
const float TAU=6.283185307;
vec3 curve(vec3 a,vec3 b,vec3 c,vec3 d,float t) {
    float s=1.-t;
    return a*s*s*s+3.*s*t*(s*b+t*c)+d*t*t*t;
}
vec3 tangent(mat4 path,float t) {
    float u=1.-t;
    return 3.*(u*u*(path[1]-path[0])+2.*u*t*(path[2]-path[1])+t*t*(path[3]-path[2])).xyz;
}
vec3 center(mat4 path,float t) {
    return curve(path[0].xyz,path[1].xyz,path[2].xyz,path[3].xyz,t);
}
float radius(float s) {
    return 15.4+4.6*(1.-smoothstep(.05,.76,s))+.38*exp(-pow(abs((s-.49)/.18),2.));
}
// One continuous surface from the shoulder to the tip. The thumb is a
// rounded lobe of the inner palm, tucking in when the two pads come close.
vec3 armPoint(vec2 f) {
    float t=clamp(f.y,0.,1.), a=f.x*TAU;
    mat4 path=uArms[uArg>0.?0:1];
    float grip=path[0].w, thumb=path[1].w, touch=path[2].w, strike=path[3].w;
    vec3 wrist=path[3].xyz, palm=uModel[3].xyz;
    vec3 across=uModel[0].xyz, down=uModel[1].xyz, front=uModel[2].xyz;
    float x=cos(a), y=sin(a);
    if(t<.69) {
        // Close the shoulder with a hemisphere sharing the first tangent.
        // On far reaches the back of this ring can clear the moving chest.
        float s=max(0.,(t-.09)/.60);
        float cap=max(0.,1.-t/.09)*.5*PI;
        vec3 dir=normalize(tangent(path,s));
        vec3 axisX=normalize(across-dot(across,dir)*(front+dir)/max(.001,1.+dot(front,dir)));
        vec3 axisY=normalize(cross(dir,axisX));
        float width=radius(s), height=mix(width,13.6,smoothstep(.51,1.,s));
        return center(path,s)-dir*width*sin(cap)+cos(cap)*(width*x*axisX+height*y*axisY);
    }
    float s=(t-.69)/.155;
    float bend=min(1.,s), phi=max(0.,s-1.)*.5*PI;
    float c=max(0.,cos(phi)), tip=sin(phi), along=bend+tip;
    float spread=smoothstep(0.,1.,bend);
    float width=mix(15.4,17.9+strike*.4,spread);
    float height=mix(13.6,14.2+2.8*c*y,spread);
    vec3 cen=mix(wrist,palm,bend)+front*((16.5+grip*2.)*tip);
    // Spread the load across the underside. The contact patch fades out
    // at both sides and at the pole so the fingertip always closes.
    float load=touch*(1.-grip);
    cen+=down*load*(.85*spread+4.1*smoothstep(0.,1.,tip));
    vec2 st=vec2(c*x/.72,(along-1.12)/.71);
    float pad=max(0.,1.-dot(st,st));
    float press=smoothstep(.12,.78,c*y)*spread;
    vec3 p=cen+c*(width*x*across+height*y*down);
    p+=down*(pad*pad*1.4*max(0.,y)*(1.-touch));
    p.y=mix(p.y,min(palm.y+17.*down.y,p.y+1.85),load*press);
    // A small patch of skin rolls out around the thumb. Expand the
    // centre in both tangent directions to keep its end rounded.
    float theta=.29+.13*grip;
    vec3 inner=-uArg*across;
    float facing=-uArg*x*cos(theta)+y*sin(theta);
    float tr=y*cos(theta)+uArg*x*sin(theta);
    vec2 d=vec2(tr*1.72,(along-1.18)*1.42);
    float bump=thumb*pow(max(0.,1.-dot(d,d)),2.)*smoothstep(.6,.83,facing);
    vec3 axis=cos(theta)*inner+sin(theta)*down;
    vec3 radial=cos(theta)*down-sin(theta)*inner;
    return p+bump*((9.8+.9*grip)*axis+radial*(.55+10.*d.x)+front*(2.+10.*d.y));
}
// Approximate the chest sections in Sculpt.cs in the same moving frame
// as the skin. Recover the bind height through the head/torso blend.
float chestDistance(vec3 p,out vec3 n,out vec3 q) {
    q=(inverse(uTorso)*vec4(p,1.)).xyz;
    mat4 frame;
    for(int i=0;i<3;i++){
        float a=smoothstep(32.,104.,q.y);
        frame=uFace*(1.-a)+uTorso*a;
        q=(inverse(frame)*vec4(p,1.)).xyz;
    }
    float neck=max(0.,59.-q.y), chest=smoothstep(59.,82.,q.y);
    float belly=max(0.,q.y-80.);
    vec2 r=vec2(39.4,36.3)+neck*neck*vec2(.016,.036)
          +chest*vec2(3.35,2.9)+belly*vec2(.071,.12);
    vec2 d=q.xz/r;
    vec2 outward=d/r;
    n=normalize(transpose(inverse(mat3(frame)))*vec3(outward.x,
        (-.12+.043*neck)*length(outward),outward.y));
    return (length(d)-1.)*47.;
}
// Both meshes evaluate the same moving fillet. Project onto the actual
// upper arm, then round the intersection and share its normals and shadow.
void shoulder(mat4 path) {
    vec3 axis=path[3].xyz-path[0].xyz;
    float s=clamp(dot(P-path[0].xyz,axis)/dot(axis,axis),0.,.88);
    for(int i=0;i<3;i++){
        vec3 v=tangent(path,s);
        s=clamp(s+dot(P-center(path,s),v)/dot(v,v),0.,.88);
    }
    vec3 delta=P-center(path,s);
    float armD=length(delta)-radius(s);
    if(armD>21.)return;
    vec3 chestN,q;
    float bodyD=chestDistance(P,chestN,q);
    float diff=bodyD-armD;
    float fade=(1.-smoothstep(8.,20.,max(armD,bodyD)))*smoothstep(33.,47.,q.y);
    if(uMaterial==6) fade*=smoothstep(0.,7.,abs(Q.x));
    else fade*=1.-smoothstep(.52,.68,uv.y);
    float w=fade*(1.-smoothstep(6.,17.,abs(diff)));
    if(w<=0.)return;
    vec3 armN=normalize(delta+.06*tangent(path,s)*sin(PI*s));
    vec3 blend=normalize(mix(chestN,armN,smoothstep(-16.,16.,diff)));
    float h=max(0.,1.-abs(diff)/16.);
    P+=blend*(3.4*h*h*fade);
    N=normalize(mix(N,blend,w));
    float under=smoothstep(-.25,.85,armN.y);
    joinShade=vec2(w,.953-.15*under-.053*h);
}
void main(){
    C=color; Q=position; U=uv;
    joinShade=vec2(0.,1.);
    vec3 p=position,n=normal;
    int m=uMaterial;
    if(m==14) {
        P=armPoint(uv);
        float v=clamp(uv.y,.002,.998);
        vec3 du=armPoint(vec2(uv.x+.002,v))-armPoint(vec2(uv.x-.002,v));
        vec3 dv=armPoint(vec2(uv.x,v+.001))-armPoint(vec2(uv.x,v-.001));
        N=normalize(cross(du,dv));
        float tip=max(0.,uv.y-.845)*PI/.31;
        Q=vec3(vec2(cos(uv.x*TAU),sin(uv.x*TAU))*cos(tip),uv.y);
    } else {
        if(m==18||m==19){
            float side=uArg, a=(uv.x-.5)*PI;
            float blink=uMood[1][side<0.?0:1];
            float top=-1.171+.49*uMood[0].z-.13*uState[0].w+side*uMood[0].y*.036;
            float bottom=(side<0.?.922:.927)-.35*uMood[0].z+.196*uState[0].w-.033*uMood[0].y*side;
            float e=m==18?-1.:1.;
            float corner=sin(a);
            float edge=(m==18?top:bottom)-.069*corner*side-.079*abs(corner)*e;
            float seam=.081-.091*corner*side-.125*corner*corner;
            float close=clamp(blink+.41*abs(corner)*blink*(1.-blink),0.,1.);
            float angle=mix(edge,seam-e*.011,close);
            angle=mix(angle,seam-e*.011,smoothstep(.82,1.,abs(corner)));
            angle=mix(angle,e*3.145,uv.y);
            vec3 outward=vec3(sin(a),cos(a)*sin(angle),cos(a)*cos(angle));
            float thick=1.2*smoothstep(.0,.13,uv.y)+.38*smoothstep(.2,.8,uv.y);
            p=outward*(13.04+thick*(.75+.25*smoothstep(.0,.45,cos(a))));Q=outward;
            n=normalize(outward-e*vec3(0,cos(angle),-sin(angle))*(1.-smoothstep(.0,.092,uv.y))*.82);
        }
        float jaw=uMood[0].x;
        if(m==7||m==8){
            p=mix(p,color,uArg);
            // Ease the lip normals into the convex cheeks near the seam.
            vec3 cheek=normalize(vec3(p.x,(p.y+3.)*.76,p.z));
            n=normalize(mix(n,cheek,uArg*(.52+.48*smoothstep(.02,.31,uv.y))));
        }
        if(m==9)p.z-=24.*smoothstep(.0,.84,uArg);
        if(m>=6 && m<=8){
            float k=smoothstep(-2.,34.,p.y);
            float weight=k*(1.-smoothstep(38.,89.,p.y))*smoothstep(-8.,32.,p.z);
            if(m!=6)weight=k*(1.-smoothstep(38.,89.,p.y));
            float cheeks=exp(-pow(abs((p.y-12.)/22.),2.));
            float pull=uMood[0].y*(p.x/45.)+3.3*uMood[0].w*pow(abs(p.x/45.),2.);
            p.y+=jaw*weight-pull*cheeks*smoothstep(-18.,4.,p.z);
            if(m==6)p.y-=1.7*uState[0].z*exp(-dot(vec2(abs(p.x)-38.,p.y+8.),vec2(abs(p.x)-38.,p.y+8.))/270.)*smoothstep(0.,34.,p.z);
            p.z-=.16*jaw*weight;
        }else if(m==10){
            p.y+=jaw*.93;
            p.x+=uMood[0].y*1.4;
            p.z-=jaw*.17+21.*smoothstep(.0,.84,uArg);
        }else if(m==11) {
            float k=smoothstep(16.,84.,-p.y);
            // Bend the soft upper pinna in depth, leaving its rooted end
            // fixed. Transform the normals by the inverse transpose shear.
            float bend=uMood[1][uArg<0.?2:3];
            float f=clamp((-p.y-16.)/68.,0.,1.);
            float dx=2.6*sin(uState[1].w*2.1)*cos(uArg*1.1+uState[1].w);
            float dz=8.*uState[0].w+4.6*uMood[2].z+sin(uState[1].w*3.1)*uArg*3.;
            p.xz+=k*vec2(dx,dz+bend);
            n.y+=(dx*n.x+(dz+bend)*n.z)*6.*f*(1.-f)/68.;
        }
        P=(uModel*vec4(p,1.)).xyz;
        N=normalize(transpose(inverse(mat3(uModel)))*n);
        if(m==6) {
            float a=smoothstep(32.,104.,position.y);
            vec3 back=(uTorso*vec4(p,1.)).xyz;
            vec3 delta=back-P;
            P=mix(P,back,a);
            vec3 n1=normalize(transpose(inverse(mat3(uTorso)))*n);
            float hips=smoothstep(102.,155.,position.y);
            back=(uLimb*vec4(p,1.)).xyz;
            P=mix(P,back,hips);
            n1=normalize(mix(n1,transpose(inverse(mat3(uLimb)))*n,hips));
            vec3 ny=normalize(mix(uModel[1].xyz,uTorso[1].xyz,a));
            N=normalize(mix(N,n1,a)-ny*dot(N,delta)*(.017*4.*a*(1.-a)));
        }
        if(m==5){
            U.x=uKeys[int(uv.x)];
            P.y+=U.x*uArg;
        }
        if(m<=5){
            // The signed X scale mirrors desk positions and normals together.
            // Body, viewpoint, lighting and screen-space overlays stay put.
            vec3 scale=vec3(uState[3].w,uMood[3].xy);
            P=(P-vec3(0.,350.,0.))*scale+vec3(0.,uState[3].z,0.);
            N=normalize(N/scale);
        }
    }
    // Evaluate the same rounded haunch and ankle normals on both meshes.
    // The blend is in bind space so neither the seam nor the soft shadow
    // travels when the chest turns above the planted feet.
    if((m==6||m==12) && Q.y>132. && Q.z<33.){
        vec3 q=vec3(m==12?Q.x*uArg:Q.x,Q.yz);
        vec3 hip=(q-vec3(0.,144.,-11.))/vec3(55.,42.,51.);
        vec3 leg=(q-vec3(sign(q.x)*(36.+.15*q.z),161.,8.))/vec3(22.,22.,44.);
        float delta=(length(hip)-1.)*51.-(length(leg)-1.)*24.;
        float w=smoothstep(132.,145.,q.y)*smoothstep(-41.,-23.,q.z)*(1.-smoothstep(15.,33.,q.z))
               *(1.-smoothstep(174.,183.,q.y))*(1.-smoothstep(7.,18.,abs(delta)));
        vec3 rounded=mix(hip*vec3(1.,1.3,1.),leg*vec3(1.1,1.1,.55),smoothstep(-10.,10.,delta));
        N=normalize(mix(N,normalize(mat3(uLimb)*rounded),w));
        joinShade=vec2(w,.885-.15*exp(-dot(vec2(q.x,q.y-166.),vec2(q.x,q.y-166.))/394.));
    }
    if(m==14 && uv.y<.68) shoulder(uArms[uArg>0.?0:1]);
    if(m==6 && Q.y>30. && Q.y<125. && Q.z>-23.) shoulder(uArms[Q.x>0.?0:1]);
    // One upright world for the skinned character, desktop and shadows.
    // Only the camera moves. Rotate lighting normals into eye space too.
    float c=uState[2].x,s=uState[2].y,b=uState[2].z,zoom=uState[2].w;
    float a=sqrt(1.-b*b);
    mat3 view=mat3(c,-b*s,-a*s, 0.,a,-b, s,b*c,a*c);
    vec3 pivot=b>0.?vec3(0.,226.,0.):vec3(0.,211.,0.);
    vec3 eye=view*(P-pivot);
    eye.x-=s*uMood[3].w;
    N=view*N;
    // Carry all props, contact shadows and palms in one rigid frame.
    vec2 bank=uMood[2].xy;
    mat2 roll=mat2(bank.x,bank.y,-bank.y,bank.x);
    eye.xy=roll*eye.xy+uState[3].xy;
    N.xy=roll*N.xy;
    // The long lens keeps the brow nearly level while showing the
    // thickness of the keycaps and the ellipse of the seat below.
    float w=b>0.?1.-eye.z/3000.:1.;
    gl_Position=vec4(eye.xy*(zoom/256.),-eye.z/650.,w);
}
