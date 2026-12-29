#version 330 core
layout(location=0) in vec3 position;
layout(location=1) in vec3 normal;
layout(location=2) in vec3 color;
layout(location=3) in vec2 uv;
uniform mat4 uModel, uState;
uniform int uMaterial;
uniform float uArg;
out vec3 P,N,C,Q;
out vec2 U;
const float TAU=6.283185307;
vec3 curve(vec3 a,vec3 b,vec3 c,vec3 d,float t) {
    float s=1.-t;
    return a*s*s*s+3.*s*t*(s*b+t*c)+d*t*t*t;
}
void main(){
    Q=position; C=color; U=uv;
    vec3 p=position,n=normal;
    float joy=uState[0].w;
    if(uMaterial==14) {
        float side=uArg;
        float t=uv.y;
        vec3 a=uModel[3].xyz;
        vec3 d=(side<0.?uState[2]:uState[3]).xyz;
        vec3 b=a+vec3(side*42.,mix(6.,-5.,joy),24.);
        vec3 c=mix(a,d,.67)+vec3(side*(20.-joy*14.),23.-joy*24.,-8.);
        vec3 dir=normalize(curve(a,b,c,d,t+.002)-curve(a,b,c,d,t-.002));
        vec3 right=normalize(cross(vec3(0.,1.,0.),dir));
        vec3 up=cross(dir,right);
        float r=15.8+5.9*(1.-smoothstep(0.,.43,t))+1.6*smoothstep(.5,.91,t);
        vec3 radial=cos(uv.x*TAU)*right+sin(uv.x*TAU)*up;
        P=curve(a,b,c,d,t)+radial*r;
        N=normalize(radial+dir*(.08-.14*t));
    } else {
        float jaw=.044*uState[1].z+.46*joy+.115*uState[1].x;
        if(uMaterial>=6 && uMaterial<=8){
            float k=smoothstep(-1.,35.,p.y);
            float falloff=1.-.78*smoothstep(36.,76.,p.y);
            p.y+=jaw*k*33.*falloff;
            p.z-=jaw*k*2.;
        } else if(uMaterial==10) p.y+=jaw*32.;
        P=(uModel*vec4(p,1.)).xyz;
        N=normalize(transpose(inverse(mat3(uModel)))*n);
    }
    // Orthographic camera. Pixels are read directly into the top-down DIB.
    gl_Position=vec4(P.x/256., (P.y+.44*P.z)/256.-1.,(.44*P.y-P.z)/650.,1.);
}
