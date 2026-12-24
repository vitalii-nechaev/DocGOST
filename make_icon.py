from PIL import Image,ImageDraw
s=8
im=Image.new("RGBA",(64*s,64*s))
d=ImageDraw.Draw(im)
def points(p):return [(x*s,y*s) for x,y in p]
def rect(x,y,X,Y,r,col):d.rounded_rectangle((x*s,y*s,X*s,Y*s),r*s,fill=col)
def line(p,w,col):d.line(points(p),fill=col,width=w*s,joint='curve')
def dot(x,y,r,col):d.ellipse(((x-r)*s,(y-r)*s,(x+r)*s,(y+r)*s),fill=col)
rect(1,1,63,63,14,'#1466BA')
d.polygon(points([(15,9),(38,9),(50,21),(50,55),(15,55)]),fill='#F5FBFF')
d.polygon(points([(38,9),(38,21),(50,21)]),fill='#82CFFF')
line([(21,19),(31,19)],3,'#1761AE')
line([(21,26),(43,26)],3,'#1761AE')
line([(15,44),(23,44),(32,35),(42,35)],4,'#057E81')
line([(29,49),(36,43),(50,43)],4,'#057E81')
for x,y in [(42,35),(29,49)]:
 dot(x,y,4,'#057E81')
 dot(x,y,1.4,'white')
im=im.resize((256,256),Image.Resampling.LANCZOS)
im.save("v2/DocGOST2.png")
im.save("v2/DocGOST2.ico",sizes=[(i,i) for i in [16,20,24,32,40,48,64,128,256]])
