-- writes every global number and engine function of a server to data/globals.txt, for Tools/lua_data.py
local lines = {}

local function add( kind, name, value )
	lines[ #lines + 1 ] = kind .. " " .. name .. ( value and " " .. value or "" )
end

for name, value in SortedPairs( _G ) do
	if ( isnumber( value ) ) then
		add( "V", name, "number " .. value )
	elseif ( istable( value ) and value != _G and value != package.loaded ) then
		for key, inner in pairs( value ) do
			if ( isnumber( inner ) ) then add( "N", name .. "." .. tostring( key ), inner ) end
		end
	end
end

file.Write( "globals.txt", table.concat( lines, "\n" ) )
